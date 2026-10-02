using System.Text;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>What one in-process tool invocation produced.</summary>
/// <param name="ExitCode">The tool's exit code.</param>
/// <param name="Stdout">Everything written to stdout, LF-normalised.</param>
/// <param name="Stderr">Everything written to stderr, LF-normalised.</param>
internal sealed record ToolRun(int ExitCode, string Stdout, string Stderr)
{
    /// <summary>Non-empty stderr lines, in the order the tool emitted them.</summary>
    internal string[] Findings =>
        Stderr.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}

/// <summary>
/// A throwaway repo tree. The tool only ever reads files under a repo root, so a temp directory
/// with the handful of paths a test cares about is a complete environment — and keeps the suite
/// from depending on the real repo's evolving dependency graph.
/// </summary>
internal sealed class TestRepo : IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private TestRepo(string root)
    {
        Root = root;
    }

    /// <summary>Absolute path of the temp repo root.</summary>
    internal string Root { get; }

    /// <summary>Creates an empty repo tree.</summary>
    internal static TestRepo Create()
    {
        string root = Path.Combine(Path.GetTempPath(), "rendlio-licencegate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new TestRepo(root);
    }

    /// <summary>Creates a repo tree holding the given policy text and nothing else.</summary>
    internal static TestRepo WithPolicy(string json)
    {
        TestRepo repo = Create();
        repo.Write(Message.PolicyRelativePath, json);
        return repo;
    }

    /// <summary>Writes a repo-relative file, creating parent directories.</summary>
    internal void Write(string relativePath, string content)
    {
        string absolute = Absolute(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
        File.WriteAllBytes(absolute, Utf8NoBom.GetBytes(content));
    }

    /// <summary>Absolute path for a repo-relative, forward-slashed path.</summary>
    internal string Absolute(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Runs the tool against this repo with <c>--repo-root</c> already supplied.</summary>
    internal ToolRun Run(params string[] args) => RunRaw([.. args, "--repo-root", Root]);

    /// <summary>Runs the tool with a verbatim argument list, from an unrelated working directory.</summary>
    internal static ToolRun RunRaw(string[] args, string? currentDirectory = null)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int exitCode = Program.Run(args, stdout, stderr, currentDirectory ?? Path.GetTempPath());
        return new ToolRun(exitCode, Normalize(stdout.ToString()), Normalize(stderr.ToString()));
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A stray handle on a temp tree must never fail a test.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>
/// Locates the repo root by walking up from the test assembly to <c>rendlio.sln</c>. Not from a
/// compile-time source path: CI's deterministic-source-path rewriting would break that.
/// </summary>
internal static class RepoRoot
{
    internal static string Path { get; } = Locate();

    private static string Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(System.IO.Path.Combine(directory.FullName, "rendlio.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException($"Could not find rendlio.sln above '{AppContext.BaseDirectory}'.");
    }
}
