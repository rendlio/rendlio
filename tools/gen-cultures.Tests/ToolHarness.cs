using System.Globalization;
using System.Text;
using Rendlio.Tools.GenCultures;

namespace GenCultures.Tests;

/// <summary>What one in-process tool invocation produced.</summary>
/// <param name="ExitCode">The tool's exit code.</param>
/// <param name="Stdout">Everything written to stdout, LF-normalised and trimmed.</param>
/// <param name="Stderr">Everything written to stderr, LF-normalised and trimmed.</param>
internal sealed record ToolRun(int ExitCode, string Stdout, string Stderr);

/// <summary>Drives the tool and hosts the small helpers every test file needs.</summary>
internal static class ToolHarness
{
    /// <summary>Runs one invocation in-process.</summary>
    /// <param name="currentDirectory">Where the repo-root walk starts.</param>
    /// <param name="args">The command line.</param>
    /// <returns>The invocation's exit code and streams.</returns>
    internal static ToolRun Run(string currentDirectory, params string[] args)
    {
        using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        int exit = Program.Run(args, stdout, stderr, currentDirectory);
        return new ToolRun(exit, Normalize(stdout.ToString()), Normalize(stderr.ToString()));
    }

    /// <summary>
    /// A throwaway directory carrying the repo-root marker, so a <c>generate</c> run writes into
    /// temp instead of into <c>src/</c>.
    /// </summary>
    /// <returns>The temp root; delete it with <see cref="Delete"/>.</returns>
    internal static string CreateTempRepo()
    {
        string root = Path.Combine(Path.GetTempPath(), "rendlio-gencultures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, RepoLocator.MarkerFileName), string.Empty);
        return root;
    }

    /// <summary>Removes a temp root, ignoring a directory another process still holds open.</summary>
    /// <param name="root">The temp root.</param>
    internal static void Delete(string root)
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp directory is not worth failing a green test over.
        }
    }

    /// <summary>Runs an action with both thread cultures forced.</summary>
    /// <typeparam name="T">What the action returns.</typeparam>
    /// <param name="culture">The culture to force.</param>
    /// <param name="action">The action.</param>
    /// <returns>What the action returned.</returns>
    internal static T InCulture<T>(string culture, Func<T> action)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo previousUi = CultureInfo.CurrentUICulture;
        try
        {
            var forced = CultureInfo.GetCultureInfo(culture);
            CultureInfo.CurrentCulture = forced;
            CultureInfo.CurrentUICulture = forced;
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    /// <summary>Reads a file the tool wrote, without letting a BOM be swallowed.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The decoded text.</returns>
    internal static string ReadRaw(string path) =>
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(File.ReadAllBytes(path));

    /// <summary>LF-normalises and trims, so a CRLF working copy cannot fail an assertion.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The normalised text.</returns>
    internal static string Normalize(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Trim('\n');
}
