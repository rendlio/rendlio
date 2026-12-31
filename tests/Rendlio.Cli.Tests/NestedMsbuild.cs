using System.Diagnostics;
using System.Globalization;

namespace Rendlio.Cli.Tests;

/// <summary>One <c>dotnet msbuild</c> of this repository, started from inside a test.</summary>
internal static class NestedMsbuild
{
    /// <summary>
    /// How long one evaluation may take before it is a hang rather than a slow computer. It takes a second or
    /// two on an idle one, and 97 seconds were measured on a busy one (2026-12-30).
    /// </summary>
    private const int PatienceMilliseconds = 600_000;

    /// <summary>
    /// The program that launched this test host, so that the evaluation takes the same SDK, the one
    /// global.json pins. Falls back to PATH when the SDK did not export it.
    /// </summary>
    private static string DotnetHost { get; } =
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet";

    /// <summary>
    /// What MSBuild exports to its children. The test host is one of them, and left in place these could point
    /// the evaluation at another SDK. <c>Platform</c> and <c>SOURCE_DATE_EPOCH</c> are the caller's to set.
    /// </summary>
    private static readonly string[] Leaked =
    [
        "MSBUILD_EXE_PATH",
        "MSBuildExtensionsPath",
        "MSBuildExtensionsPath32",
        "MSBuildExtensionsPath64",
        "MSBuildLoadMicrosoftTargetsReadOnly",
        "MSBuildSDKsPath",
        "Platform",
        "SOURCE_DATE_EPOCH",
    ];

    /// <summary>The command, in the root of the repository and without what leaks from the outer build.</summary>
    /// <param name="project">The project, from the root of the repository, or an absolute path.</param>
    /// <param name="arguments">The switches.</param>
    /// <returns>What to start.</returns>
    internal static ProcessStartInfo Command(string project, params string[] arguments)
    {
        string path = Path.Combine(CliTestPaths.Root, project.Replace('/', Path.DirectorySeparatorChar));
        File.Exists(path).ShouldBeTrue($"'{project}' has moved");
        var startInfo = new ProcessStartInfo(DotnetHost)
        {
            WorkingDirectory = CliTestPaths.Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("msbuild");
        startInfo.ArgumentList.Add(path);
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (string name in Leaked)
        {
            startInfo.Environment.Remove(name);
        }

        return startInfo;
    }

    /// <summary>Runs it and asks for success.</summary>
    /// <param name="startInfo">The command.</param>
    /// <returns>What it wrote to stdout.</returns>
    internal static string Run(ProcessStartInfo startInfo)
    {
        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start '{DotnetHost} msbuild'.");

        // Both pipes have a reader before the wait, and the wait is bounded: a child that hangs is then one
        // red test and not a stopped test host.
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(PatienceMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail(string.Create(
                CultureInfo.InvariantCulture,
                $"'{string.Join(' ', startInfo.ArgumentList)}' did not end within {PatienceMilliseconds} ms."));
        }

        string stdout = output.GetAwaiter().GetResult();
        process.ExitCode.ShouldBe(0, $"stdout: {stdout}\nstderr: {error.GetAwaiter().GetResult()}");
        return stdout;
    }
}
