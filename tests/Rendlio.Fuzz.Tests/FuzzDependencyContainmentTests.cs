using System.Text.Json;

namespace Rendlio.Fuzz.Tests;

/// <summary>
/// SharpFuzz is a test-only dependency and an IL rewriter. It must never reach <c>src/</c>, and
/// the graph it drags in must stay inside the licence check ADR-005 recorded (FS-00 §5).
/// </summary>
/// <remarks>
/// <para>Both halves are the kind of rule that holds until the day someone needs one type from the
/// package and adds a reference "just for a moment". By then it is in the restore graph of
/// everything downstream of that project, and the only thing that would notice is a human reading
/// a diff.</para>
/// <para>The licence half is the same argument applied to the transitive set: ADR-005's table
/// clears exactly three packages, so a fourth appearing in the harness's lock file means the
/// recorded check no longer covers what is actually restored — which is precisely when nobody
/// re-runs it.</para>
/// </remarks>
public class FuzzDependencyContainmentTests
{
    /// <summary>The dependency ADR this work item added, per FS-00 §5.</summary>
    private const string Adr = "docs/adr/005-sharpfuzz-fuzzing.md";

    /// <summary>The harness's committed restore graph.</summary>
    private const string HarnessLockFile = "tests/Rendlio.Fuzz/packages.lock.json";

    [Fact]
    public void No_engine_project_references_SharpFuzz()
    {
        foreach (string project in SourceFiles("src", "*.csproj"))
        {
            File.ReadAllText(project).ShouldNotContain(
                "SharpFuzz",
                customMessage: $"'{Relative(project)}' references SharpFuzz. It is an IL rewriter "
                    + "and a fuzzing runtime: test-only by FS-12 §14, and nothing under src/ may "
                    + "reach it. Fuzz through the public surface from tests/Rendlio.Fuzz instead.");
        }
    }

    [Fact]
    public void No_engine_project_resolves_SharpFuzz_transitively()
    {
        // The lock files are the honest answer — a csproj can stay clean while a ProjectReference
        // pulls the package in from somewhere else. bin/ and obj/ are excluded deliberately:
        // project.assets.json and the .nuget.dgspec.json under obj/ describe the whole SOLUTION
        // graph, so every src project's obj/ mentions SharpFuzz and always will. Reading those
        // would make this test fail forever and teach the next person to delete it.
        foreach (string lockFile in SourceFiles("src", "packages.lock.json"))
        {
            File.ReadAllText(lockFile).ShouldNotContain(
                "SharpFuzz",
                customMessage: $"'{Relative(lockFile)}' resolves SharpFuzz. Something under src/ "
                    + "now depends on the fuzzing runtime, directly or through a project reference.");
        }
    }

    [Fact]
    public void Every_package_the_harness_resolves_is_cleared_by_the_licence_ADR()
    {
        // FS-00 §5 admits MIT/Apache-2.0/BSD/OFL only, and the record of that check is the ADR.
        // A package in the lock file with no row there is an unreviewed licence.
        string adr = File.ReadAllText(RepoTree.Absolute(Adr));
        IReadOnlyList<(string Id, string Version)> resolved = ResolvedPackages();

        resolved.ShouldNotBeEmpty();
        foreach ((string id, string version) in resolved)
        {
            adr.ShouldContain(
                $"| {id} | {version} |",
                customMessage: $"'{id} {version}' is in {HarnessLockFile} but has no row in {Adr}'s "
                    + "licence table. Adding a package requires the licence to be recorded there "
                    + "(FS-00 §5) — a transitive one included.");
        }
    }

    [Fact]
    public void The_licence_ADR_records_the_version_central_management_pins()
    {
        // Central package management is the single version source; the ADR quotes it. When the pin
        // moves, the recorded licence check has to be re-done against the new version, and this is
        // what makes that unavoidable rather than optional.
        string properties = File.ReadAllText(RepoTree.Absolute("Directory.Packages.props"));

        properties.ShouldContain(
            "<PackageVersion Include=\"SharpFuzz\"",
            customMessage: "SharpFuzz must stay pinned in Directory.Packages.props — the repo "
                + "restores in locked mode on CI and the harness project declares no version.");

        (string _, string version) = ResolvedPackages().Single(package =>
            string.Equals(package.Id, "SharpFuzz", StringComparison.Ordinal));

        properties.ShouldContain($"Include=\"SharpFuzz\" Version=\"{version}\"");
    }

    [Fact]
    public void FS12_points_at_the_ADR_by_the_path_it_actually_has()
    {
        // FS-12 §14 names the ADR so a reader arriving from the spec can find the licence decision.
        // A renamed or renumbered ADR silently breaks that; nothing else would catch it.
        File.Exists(RepoTree.Absolute(Adr)).ShouldBeTrue();
        File.ReadAllText(RepoTree.Absolute(RepoTree.SecurityFs)).ShouldContain(Adr);
    }

    /// <summary>
    /// Files under one repo directory, skipping build output. Anything under <c>bin/</c> or
    /// <c>obj/</c> is a restore or compile artifact, not a checked-in declaration.
    /// </summary>
    /// <param name="directory">Repo-relative directory to walk.</param>
    /// <param name="pattern">File-name pattern.</param>
    /// <returns>Absolute paths.</returns>
    private static string[] SourceFiles(string directory, string pattern)
    {
        string root = RepoTree.Absolute(directory);
        string[] found =
        [
            .. Directory
                .EnumerateFiles(root, pattern, SearchOption.AllDirectories)
                .Where(static path => !IsBuildOutput(path)),
        ];

        // Self-check: an empty sweep would pass every assertion above without reading anything.
        found.ShouldNotBeEmpty($"No '{pattern}' under '{directory}' — this test is walking nothing.");
        return found;
    }

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(static segment => segment is "bin" or "obj");

    /// <summary>The packages (not project references) the harness's lock file resolves.</summary>
    /// <returns>Id and resolved version for each.</returns>
    private static (string Id, string Version)[] ResolvedPackages()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepoTree.Absolute(HarnessLockFile)));

        var packages = new List<(string, string)>();
        foreach (JsonProperty framework in document.RootElement.GetProperty("dependencies").EnumerateObject())
        {
            foreach (JsonProperty dependency in framework.Value.EnumerateObject())
            {
                // "Project" entries are the repo's own assemblies and carry no licence of their own.
                if (dependency.Value.TryGetProperty("resolved", out JsonElement resolved))
                {
                    packages.Add((dependency.Name, resolved.GetString() ?? string.Empty));
                }
            }
        }

        return [.. packages];
    }

    private static string Relative(string absolute) =>
        Path.GetRelativePath(RepoTree.Root(), absolute).Replace('\\', '/');
}
