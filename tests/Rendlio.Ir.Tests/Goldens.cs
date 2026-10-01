using System.Text;

namespace Rendlio.Ir.Tests;

/// <summary>
/// Locates <c>spec/fixtures/</c> and compares golden bytes with a diff a human can act on. Golden
/// IR is the unit-level oracle (FS-00 §11), so the comparison is over raw bytes — line endings,
/// indentation and the trailing newline are part of the contract (FS-08 §6).
/// </summary>
internal static class Goldens
{
    private static readonly string RepositoryRoot = LocateRepositoryRoot();

    private static readonly string FixturesRoot = Path.Combine(RepositoryRoot, "spec", "fixtures");

    /// <summary>Reads a fixture file exactly as committed.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The file bytes.</returns>
    internal static byte[] ReadAllBytes(string relativePath) => File.ReadAllBytes(Resolve(relativePath));

    /// <summary>Resolves a path under <c>spec/fixtures/</c>.</summary>
    /// <param name="relativePath">Path under <c>spec/fixtures/</c>, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string Resolve(string relativePath) =>
        Path.Combine(FixturesRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Resolves a path relative to the repository root, for gates that live outside <c>spec/fixtures/</c>.</summary>
    /// <param name="relativePath">Path under the repository root, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string ResolveRepositoryPath(string relativePath) =>
        Path.Combine(RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Asserts byte equality, reporting the first differing line on failure.</summary>
    /// <param name="expected">The golden bytes.</param>
    /// <param name="actual">The produced bytes.</param>
    /// <param name="what">What is being compared, for the failure message.</param>
    internal static void AssertBytesEqual(byte[] expected, byte[] actual, string what)
    {
        if (expected.AsSpan().SequenceEqual(actual))
        {
            return;
        }

        Assert.Fail(BuildDiff(expected, actual, what));
    }

    private static string BuildDiff(byte[] expected, byte[] actual, string what)
    {
        int firstDifference = 0;
        int shared = Math.Min(expected.Length, actual.Length);
        while (firstDifference < shared && expected[firstDifference] == actual[firstDifference])
        {
            firstDifference++;
        }

        string[] expectedLines = Decode(expected).Split('\n');
        string[] actualLines = Decode(actual).Split('\n');
        int line = 1;
        for (int i = 0; i < firstDifference; i++)
        {
            if (expected[i] == (byte)'\n')
            {
                line++;
            }
        }

        var message = new StringBuilder();
        message.Append(what).Append(" differs from the golden at byte ").Append(firstDifference)
               .Append(" (line ").Append(line).Append(").\n");
        message.Append("expected line: ").Append(LineAt(expectedLines, line)).Append('\n');
        message.Append("actual line:   ").Append(LineAt(actualLines, line)).Append('\n');
        message.Append("expected length ").Append(expected.Length).Append(", actual length ").Append(actual.Length);
        return message.ToString();
    }

    private static string LineAt(string[] lines, int oneBasedLine) =>
        oneBasedLine >= 1 && oneBasedLine <= lines.Length ? Quote(lines[oneBasedLine - 1]) : "<past end of file>";

    private static string Quote(string line) => "\"" + line.Replace("\r", "\\r", StringComparison.Ordinal) + "\"";

    private static string Decode(byte[] bytes) => new UTF8Encoding(false).GetString(bytes);

    private static string LocateRepositoryRoot()
    {
        // Walk up from the test binaries to the repo root, recognised the way tools/gen-features
        // recognises it: the directory that contains spec/features.yaml.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "spec", "features.yaml")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            "Could not locate the repository root: no spec/features.yaml above " + AppContext.BaseDirectory + ".");
    }
}
