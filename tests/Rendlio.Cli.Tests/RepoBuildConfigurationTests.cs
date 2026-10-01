using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Guards the repo-wide build-platform pin (FS-00 §5, <c>Directory.Build.props</c> "Build
/// platform"). MSBuild honours a <c>Platform</c> environment variable for a bare-project build,
/// so without the pin an ambient <c>Platform=x64</c> gives a project-scoped build its own
/// <c>bin/x64/&lt;Configuration&gt;/&lt;TFM&gt;/</c> tree while a solution build writes
/// <c>bin/&lt;Configuration&gt;/&lt;TFM&gt;/</c>. Two trees means a project-scoped test run with
/// the no-build switch can execute a stale assembly and report a verdict — green or red — for
/// code that was never compiled, with nothing but the assembly path to give it away.
/// <para>
/// These tests live in this project because CI is itself one of the exposed callers: the "CLI
/// spec snapshot check" step in <c>.github/workflows/build.yml</c> runs
/// <c>dotnet test tests/Rendlio.Cli.Tests</c> with the no-build switch straight after a
/// solution build.
/// </para>
/// </summary>
public class RepoBuildConfigurationTests
{
    /// <summary>MSBuild platform names that must never appear inside an output path.</summary>
    private static readonly string[] PlatformDirectoryNames =
        ["x64", "x86", "AnyCPU", "Any CPU", "ARM", "ARM32", "ARM64", "Win32", "Itanium"];

    private static readonly string[] Configurations = ["Debug", "Release"];

    [Fact]
    public void Directory_Build_props_pins_the_msbuild_platform_to_anycpu()
    {
        var props = XDocument.Load(Path.Combine(RepoRoot(), "Directory.Build.props"));

        string[] platform = PropertyValues(props, "Platform");
        string[] platforms = PropertyValues(props, "Platforms");

        Assert.Equal(["AnyCPU"], platform);
        Assert.Equal(["AnyCPU"], platforms);
    }

    [Fact]
    public void This_assembly_runs_from_a_platform_free_output_path()
    {
        string[] belowBin = OutputSegmentsBelowBin();

        // Self-check: an empty tail would make the assertion below vacuous.
        Assert.NotEmpty(belowBin);

        Assert.True(
            Configurations.Contains(belowBin[0], StringComparer.Ordinal),
            $"This assembly loaded from '{AppContext.BaseDirectory}'. Expected "
                + $"bin/<Configuration>/<TFM>/ but the first segment below bin is '{belowBin[0]}'. "
                + "A platform segment there means the Platform pin in Directory.Build.props no "
                + "longer holds, and this repo now has two output trees: a project-scoped run "
                + "with the no-build switch can execute a stale assembly built by the other one.");

        Assert.Empty(belowBin.Intersect(PlatformDirectoryNames, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void Every_solution_platform_maps_onto_any_cpu()
    {
        SolutionSections sections = ReadSolutionSections();

        // The x64/x86 solution configurations are deliberately kept: `dotnet build rendlio.sln`
        // in a shell where Platform=x64 resolves through them, and fails with MSB4126 if they
        // are dropped. They are only safe while every one of them lands on Any CPU.
        Assert.Contains("Debug|x64", sections.SolutionConfigurations);
        Assert.Contains("Release|x64", sections.SolutionConfigurations);

        Assert.NotEmpty(sections.ProjectConfigurations);
        Assert.All(
            sections.ProjectConfigurations,
            mapping => Assert.EndsWith("|Any CPU", mapping, StringComparison.Ordinal));
    }

    /// <summary>Values of every <c>&lt;name&gt;</c> property element in the file, in document order.</summary>
    private static string[] PropertyValues(XDocument props, string name) =>
        [.. props.Descendants()
            .Where(element =>
                string.Equals(element.Name.LocalName, name, StringComparison.Ordinal)
                && element.Parent is { } parent
                && string.Equals(parent.Name.LocalName, "PropertyGroup", StringComparison.Ordinal))
            .Select(element => element.Value.Trim())];

    /// <summary>
    /// The output-path segments below this assembly's <c>bin</c> directory, taken from the path
    /// relative to the repo root so a machine path that happens to contain a platform name
    /// cannot influence the result.
    /// </summary>
    private static string[] OutputSegmentsBelowBin()
    {
        string relative = Path.GetRelativePath(RepoRoot(), AppContext.BaseDirectory);
        string[] segments = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        int bin = Array.FindLastIndex(
            segments,
            segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase));

        // Self-check: the caller's assertions only mean anything for an assembly that really ran
        // out of a project's build output tree inside this repo.
        Assert.True(bin >= 0, $"'{AppContext.BaseDirectory}' has no 'bin' segment below the repo root.");

        return segments[(bin + 1)..];
    }

    private static SolutionSections ReadSolutionSections()
    {
        List<string> solutionConfigurations = [];
        List<string> projectConfigurations = [];
        string? section = null;

        foreach (string line in File.ReadLines(Path.Combine(RepoRoot(), "rendlio.sln")))
        {
            string trimmed = line.Trim();

            if (trimmed.StartsWith("GlobalSection(", StringComparison.Ordinal))
            {
                section = trimmed;
                continue;
            }

            if (string.Equals(trimmed, "EndGlobalSection", StringComparison.Ordinal))
            {
                section = null;
                continue;
            }

            if (section is null || trimmed.Length == 0)
            {
                continue;
            }

            // Both sections hold `left = right`; the right-hand side is what the build resolves to.
            string? right = trimmed.Split(" = ") is [_, string value] ? value.Trim() : null;
            if (right is null)
            {
                continue;
            }

            if (section.StartsWith("GlobalSection(SolutionConfigurationPlatforms)", StringComparison.Ordinal))
            {
                solutionConfigurations.Add(right);
            }
            else if (section.StartsWith("GlobalSection(ProjectConfigurationPlatforms)", StringComparison.Ordinal))
            {
                projectConfigurations.Add(right);
            }
        }

        return new SolutionSections(solutionConfigurations, projectConfigurations);
    }

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walks up from the test assembly rather
    /// than using a compile-time source path, which CI's deterministic-path rewriting breaks.
    /// </summary>
    private static string RepoRoot()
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

    private sealed record SolutionSections(
        IReadOnlyList<string> SolutionConfigurations,
        IReadOnlyList<string> ProjectConfigurations);
}
