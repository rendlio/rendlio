using System.Diagnostics;

namespace Rendlio.Cli.Tests;

/// <summary>
/// Pins the repo's build-output-path invariant: a PROJECT-level MSBuild evaluation must resolve
/// the same output directory a SOLUTION build writes to, on any host.
/// <para>
/// These tests live in this project because this project was the casualty. build.yml's "CLI spec
/// snapshot check" is the only project-level no-build invocation in PR CI — it runs
/// <c>dotnet test tests/Rendlio.Cli.Tests -c Release --no-build</c> after
/// <c>dotnet build rendlio.sln</c>. rendlio.sln maps every project to <c>Any CPU</c>, so the
/// solution build writes <c>bin/&lt;Config&gt;/</c>; but MSBuild seeds properties from the
/// environment, and a shell that exports <c>Platform=x64</c> (every Visual Studio Developer
/// Command Prompt does) outranks the SDK's own <c>AnyCPU</c> default and sends project-level
/// builds to <c>bin/x64/&lt;Config&gt;/</c>. The step then dies with "The test source file ... was
/// not found", and any project-level <c>--no-build</c> that happens to find an older assembly in
/// the other tree silently tests stale bits instead.
/// </para>
/// <para>
/// The root Directory.Build.props pins <c>$(Platform)</c> to close that gap; the tests below fail
/// if the pin is removed, or written as <c>Any CPU</c> (with a space), which produces a third
/// output tree because <c>$(PlatformName)</c> is not normalised.
/// </para>
/// </summary>
public sealed class BuildOutputPathTests
{
    /// <summary>
    /// Every project a workflow drives PROJECT-level after a SOLUTION build, i.e. every project
    /// where the two output trees disagreeing is load-bearing. One entry per such step:
    /// <list type="bullet">
    /// <item><c>tests/Rendlio.Cli.Tests</c> — the quick loop for the command line: <c>dotnet test
    /// tests/Rendlio.Cli.Tests --no-build</c> after a solution build.</item>
    /// <item>release.yml — <c>dotnet pack src/Rendlio.Cli --no-build</c> plus the per-RID publishes.</item>
    /// <item>release.yml — <c>dotnet pack src/Rendlio.Engine --no-build</c>, the M4 library pack;
    /// the row is kept pinned ahead of the line that will run it (FS-14 §1).</item>
    /// <item><c>tests/Rendlio.Harness</c> — kept although no workflow drives it project-level any
    /// more: release.yml's PDF/A conformance set used to <c>dotnet run</c> it <c>--no-build</c>, and
    /// now converts with the shipped binary instead. The row costs one evaluation and keeps the
    /// harness honest for a developer running it after a solution build. (corpus-nightly.yml runs a
    /// harness project <c>--no-build</c> — <c>tests/Rendlio.Harness.Cli</c>, the FS-13 §7 CLI — but
    /// builds that one project-level in the step above it, so those two agree with each other
    /// either way.)</item>
    /// </list>
    /// Add a row here when a workflow gains a project-level step against another project.
    /// <c>tests/Rendlio.Fuzz</c> and <c>tools/gen-features</c> are deliberately absent: the first
    /// publishes to an explicit <c>-o</c>, the second builds in the same invocation that runs it,
    /// so neither can read the other tree.
    /// </summary>
    public static TheoryData<string> ProjectLevelBuildTargets { get; } = new()
    {
        "tests/Rendlio.Cli.Tests/Rendlio.Cli.Tests.csproj",
        "src/Rendlio.Cli/Rendlio.Cli.csproj",
        "src/Rendlio.Engine/Rendlio.Engine.csproj",
        "tests/Rendlio.Harness/Rendlio.Harness.csproj",
    };

    /// <summary>The repo root, identified by <c>rendlio.sln</c>.</summary>
    private static string RepoRoot { get; } = LocateRepoRoot();

    /// <summary>
    /// The muxer that launched this test host, so the nested evaluation resolves the same
    /// global.json-pinned SDK. Falls back to PATH when the SDK did not export it.
    /// </summary>
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>
    /// Variables MSBuild exports to its children. The test host is itself a descendant of an
    /// MSBuild invocation, so leaving these in place could point the nested evaluation at a
    /// different SDK than global.json pins and make the result meaningless.
    /// </summary>
    private static readonly string[] LeakedMsbuildVariables =
    [
        "MSBUILD_EXE_PATH",
        "MSBuildExtensionsPath",
        "MSBuildExtensionsPath32",
        "MSBuildExtensionsPath64",
        "MSBuildLoadMicrosoftTargetsReadOnly",
        "MSBuildSDKsPath",
    ];

    [Theory]
    [MemberData(nameof(ProjectLevelBuildTargets))]
    public void Project_level_output_path_matches_the_solution_build_even_when_the_shell_exports_Platform(
        string project)
    {
        // What MSBuild hands a project when rendlio.sln builds it: Platform=AnyCPU as a genuine
        // global property, from the solution's `Any CPU` mapping.
        string solutionBuild = Evaluate(project, platformSwitch: "AnyCPU", inheritedPlatform: null);

        // What a bare `dotnet build|test|pack <project>` resolves on a VsDevCmd-flavoured shell.
        string projectBuild = Evaluate(project, platformSwitch: null, inheritedPlatform: "x64");

        projectBuild.ShouldBe(
            solutionBuild,
            $"A project-level build of {project} resolves an output path the solution build never "
            + "writes to, so every no-build step against it reads a missing or stale assembly. "
            + "Root Directory.Build.props must pin <Platform>AnyCPU</Platform> — spelled without "
            + "a space; see the rationale in that file.");
    }

    [Theory]
    [MemberData(nameof(ProjectLevelBuildTargets))]
    public void An_explicit_Platform_switch_still_overrides_the_pin(string project)
    {
        string pinned = Evaluate(project, platformSwitch: null, inheritedPlatform: null);
        string overridden = Evaluate(project, platformSwitch: "x64", inheritedPlatform: null);

        // Global properties outrank project files, so the pin must not swallow a deliberate
        // cross-target. If this fails the pin has been written as something stronger than a
        // plain property assignment (a TreatAsLocalProperty, say) and cross-targeting is broken.
        overridden.ShouldNotBe(
            pinned,
            $"-p:Platform=x64 is a global property and must still win for {project}.");
        overridden.ShouldContain("x64");
    }

    /// <summary>
    /// Ambient <c>Platform</c> values worth a separate evaluation. Plain <c>x64</c> — what every
    /// VsDevCmd and this repo's developer shells export — is already covered per-target below, and
    /// <c>x86</c> would only walk the same code path again, so neither is repeated here. These
    /// two are not redundant: <c>Any CPU</c> carries the space that <c>$(PlatformName)</c> does
    /// not normalise, so a value passed through instead of pinned yields a third
    /// <c>bin/Any CPU/&lt;Config&gt;/</c> tree; <c>ARM64</c> is a value rendlio.sln does not
    /// declare at all, where a SOLUTION build fails outright with MSB4126 — the project-level
    /// path must still resolve to the tree the solution writes.
    /// </summary>
    public static TheoryData<string> AmbientPlatformValues { get; } = new()
    {
        "Any CPU",
        "ARM64",
    };

    /// <summary>
    /// The project PR CI drives project-level with <c>--no-build</c> (build.yml's "CLI spec
    /// snapshot check"), so the one where two disagreeing output trees breaks a gate first.
    /// </summary>
    private const string CiNoBuildTarget = "tests/Rendlio.Cli.Tests/Rendlio.Cli.Tests.csproj";

    /// <summary>MSBuild platform names that must never appear as an output-path segment.</summary>
    private static readonly string[] PlatformSegmentNames =
        ["x64", "x86", "AnyCPU", "Any CPU", "ARM", "ARM32", "ARM64", "Win32", "Itanium"];

    [Theory]
    [MemberData(nameof(ProjectLevelBuildTargets))]
    public void Project_level_output_path_carries_no_platform_segment(string project)
    {
        // The first test above pins the two evaluations against EACH OTHER, which a change that
        // redirected both trees at once would satisfy by agreeing with itself. This one pins the
        // shape instead, so bin/<Config>/ is asserted outright rather than inferred.
        AssertPlatformFree(
            Evaluate(project, platformSwitch: null, inheritedPlatform: "x64"),
            project,
            ambientPlatform: "x64");
    }

    [Theory]
    [MemberData(nameof(AmbientPlatformValues))]
    public void No_ambient_Platform_value_redirects_the_output_path(string ambientPlatform)
    {
        AssertPlatformFree(
            Evaluate(CiNoBuildTarget, platformSwitch: null, inheritedPlatform: ambientPlatform),
            CiNoBuildTarget,
            ambientPlatform);
    }

    /// <summary>
    /// Asserts an evaluated <c>OutputPath</c> is <c>bin/&lt;Configuration&gt;/</c> — optionally
    /// with a TFM below it — and carries no platform segment anywhere.
    /// </summary>
    private static void AssertPlatformFree(string outputPath, string project, string ambientPlatform)
    {
        string because =
            $"{project} evaluated OutputPath '{outputPath}' with Platform={ambientPlatform} in the "
            + "environment. It must stay bin/<Configuration>/ so a project-level build lands where "
            + "the solution build writes. A platform segment gives the repo a second output tree, "
            + "and a no-build step against it then reports a verdict — green as easily as red — "
            + "for an assembly it never compiled.";

        string[] segments = outputPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        segments.ShouldNotBeEmpty(because);
        segments[0].ShouldBe("bin", because);

        string[] platformSegments =
            [.. segments.Where(segment =>
                PlatformSegmentNames.Contains(segment, StringComparer.OrdinalIgnoreCase))];
        platformSegments.ShouldBeEmpty(because);
    }

    /// <summary>
    /// Runs <c>dotnet msbuild &lt;project&gt; -getProperty:OutputPath</c> and returns the value
    /// with separators normalised to <c>/</c> so the assertions read the same on every OS.
    /// </summary>
    /// <param name="projectRelativePath">Repo-relative project path, forward-slashed.</param>
    /// <param name="platformSwitch">Value for <c>-p:Platform=</c>, or null to pass none.</param>
    /// <param name="inheritedPlatform">Value for a <c>Platform</c> environment variable in the
    /// child, or null to guarantee none — the host's own variable is always cleared first so the
    /// result does not depend on how this test process was launched.</param>
    private static string Evaluate(string projectRelativePath, string? platformSwitch, string? inheritedPlatform)
    {
        string project = Path.Combine(RepoRoot, projectRelativePath.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(project).ShouldBeTrue($"'{projectRelativePath}' has moved — update this test.");

        var startInfo = new ProcessStartInfo(DotnetHost)
        {
            WorkingDirectory = RepoRoot,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(project);
        startInfo.ArgumentList.Add("-p:Configuration=Release");
        if (platformSwitch is not null)
        {
            startInfo.ArgumentList.Add($"-p:Platform={platformSwitch}");
        }

        // -getProperty with no target evaluates the project and prints the value; it executes no
        // targets and writes nothing under bin/ or obj/, so it is safe to run inside `dotnet test`.
        startInfo.ArgumentList.Add("-getProperty:OutputPath");

        foreach (string leaked in LeakedMsbuildVariables)
        {
            startInfo.Environment.Remove(leaked);
        }

        startInfo.Environment.Remove("Platform");
        if (inheritedPlatform is not null)
        {
            startInfo.Environment["Platform"] = inheritedPlatform;
        }

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{DotnetHost} msbuild'.");

        // A single short line on stdout and normally nothing on stderr, so draining them in turn
        // before waiting cannot fill a pipe buffer.
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        process.ExitCode.ShouldBe(
            0,
            $"Evaluating {projectRelativePath} failed.\nstdout: {stdout}\nstderr: {stderr}");

        return stdout.Trim().Replace('\\', '/');
    }

    /// <summary>
    /// Walks up from the test assembly to <c>rendlio.sln</c> — not from a compile-time source
    /// path, which CI's deterministic-source-path rewriting would break.
    /// </summary>
    private static string LocateRepoRoot()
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
