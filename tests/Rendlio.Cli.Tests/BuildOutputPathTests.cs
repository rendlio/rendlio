using System.Diagnostics;

namespace Rendlio.Cli.Tests;

/// <summary>
/// A build of one project lands where the build of the solution lands, on any computer.
/// <para>
/// MSBuild seeds its properties from the environment, and a shell that exports <c>Platform=x64</c>, as every
/// Visual Studio Developer Command Prompt does, would send the build of one project to
/// <c>bin/x64/&lt;Configuration&gt;/</c>. A <c>--no-build</c> step after a build of the solution would then find
/// no assembly, or an old one. The root Directory.Build.props pins <c>$(Platform)</c> against that, for every
/// project; <see cref="RepoBuildConfigurationTests"/> reads the pin, and this asks MSBuild.
/// </para>
/// </summary>
public sealed class BuildOutputPathTests
{
    /// <summary>A project that a workflow builds with the solution and then runs by itself.</summary>
    private const string Project = "src/Rendlio.Cli/Rendlio.Cli.csproj";

    [Fact]
    public void The_shells_platform_does_not_move_the_output()
    {
        Evaluate("x64").ShouldBeOneOf("bin/Release/", "bin/Release/net10.0/");
    }

    /// <summary>The project's <c>OutputPath</c> as MSBuild resolves it, with <c>/</c> between folders.</summary>
    /// <param name="inheritedPlatform">The value of <c>Platform</c> in the environment.</param>
    /// <returns>The path.</returns>
    private static string Evaluate(string inheritedPlatform)
    {
        // -getProperty with no target evaluates the project and prints the value; it writes nothing under
        // bin/ or obj/, so it is safe to run inside `dotnet test`.
        ProcessStartInfo startInfo = NestedMsbuild.Command(Project, "-p:Configuration=Release", "-getProperty:OutputPath");
        startInfo.Environment["Platform"] = inheritedPlatform;
        return NestedMsbuild.Run(startInfo).Trim().Replace('\\', '/');
    }
}
