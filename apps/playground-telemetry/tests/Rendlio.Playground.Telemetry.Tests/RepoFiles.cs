namespace Rendlio.Playground.Telemetry.Tests;

/// <summary>
/// The committed files these rows read, located by walking up from the test assembly.
/// </summary>
/// <remarks>
/// <para>Two of the FS-16 §9 claims are properties of the REPOSITORY rather than of any one class —
/// "cardinality is bounded by the registry (spec/features.yaml)" and "never file names, content,
/// hashes, IPs, or emails" — so the rows that check them read committed files.</para>
/// <para><b>Read-only, and <c>spec/</c> in particular.</b> That tree is M1-exclusive
/// (apps/README.md rule 1); reading the registry to check a pattern against it is not editing it,
/// and it is the only way this lane can hold itself to the id vocabulary the engine owns.</para>
/// </remarks>
internal static class RepoFiles
{
    /// <summary>The lane solution, used to recognise the repository root.</summary>
    private const string Anchor = "apps/apps.sln";

    /// <summary>The feature registry FS-00 §7 makes the single source of truth.</summary>
    internal const string FeatureRegistry = "spec/features.yaml";

    /// <summary>The compat-report schema the label patterns are copied from.</summary>
    internal const string CompatReportSchema = "schemas/compat-report.v1.schema.json";

    /// <summary>The repository root, found by walking up from the test assembly.</summary>
    internal static string Root { get; } = FindRoot();

    /// <summary>Absolute path of a repo-relative file.</summary>
    /// <param name="relativePath">Path under <see cref="Root"/>, forward-slashed.</param>
    /// <returns>The absolute path.</returns>
    internal static string Absolute(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Reads a repo-relative file, newlines normalised to <c>\n</c>.</summary>
    /// <param name="relativePath">Path under <see cref="Root"/>, forward-slashed.</param>
    /// <returns>The file's text.</returns>
    internal static string ReadText(string relativePath) =>
        File.ReadAllText(Absolute(relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// Every committed <c>.cs</c> file under a set of repo-relative directories, build output
    /// excluded.
    /// </summary>
    /// <param name="directories">Repo-relative directories, forward-slashed.</param>
    /// <returns>Absolute paths, in ordinal order so a failure names the same file every run.</returns>
    internal static IReadOnlyList<string> SourceFilesUnder(params string[] directories)
    {
        ArgumentNullException.ThrowIfNull(directories);

        List<string> found = [];
        foreach (string directory in directories)
        {
            string absolute = Absolute(directory);
            Directory.Exists(absolute).ShouldBeTrue($"{directory} is not in this repository");

            found.AddRange(Directory.EnumerateFiles(absolute, "*.cs", SearchOption.AllDirectories)
                .Where(file => !IsBuildOutput(file, absolute)));
        }

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    private static bool IsBuildOutput(string file, string root) =>
        Path.GetRelativePath(root, file)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment =>
                segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || segment.Equals("obj", StringComparison.OrdinalIgnoreCase));

    private static string FindRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            string candidate = Path.Combine(
                directory.FullName,
                Anchor.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"no {Anchor} above {AppContext.BaseDirectory} — the repository root could not be located");
    }
}
