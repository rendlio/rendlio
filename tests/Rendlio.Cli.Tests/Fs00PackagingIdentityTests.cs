using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// FS-00 §2's product row and NuGet row, held to the build files that carry them. The naming table
/// is normative for "package metadata" in as many words, and two of its rows leave the documents
/// and end up in build output: <c>&lt;Product&gt;</c> is stamped onto every assembly this repo
/// compiles, and the NuGet ids are what a project will be packed under when it opts in.
/// </summary>
/// <remarks>
/// <para>Neither had anything standing behind it. <c>RepoBuildConfigurationTests</c> reads
/// <c>Directory.Build.props</c> for the platform pin and nothing else; <c>Product</c> is not a
/// value any test, analyzer or fixture compares against the document that fixes it, and it is
/// consumer-visible — it is the "Product name" on the shipped DLL's file properties and the value
/// a support engineer reads back off a user's install.</para>
/// <para>The NuGet half is the one that decays quietly rather than loudly. Nothing packs today
/// (<c>IsPackable</c> is false repo-wide and no project opts in), so a wrong id costs nothing until
/// the day somebody flips the switch — and the comment beside that switch is exactly what they
/// will read to decide which id to use. A build file naming a retired id is therefore not a stale
/// comment but a wrong instruction sitting where it will be followed.</para>
/// <para>Shape: a positive pin against the document, then a sweep for the retired form. The pin
/// alone would pass a build file that names both, and the sweep alone would pass a repo that had
/// simply stopped mentioning packages at all — the same two halves, for the same reason, as the
/// grammar pins in <see cref="FamilyContractSpineTests"/>.</para>
/// </remarks>
public sealed class Fs00PackagingIdentityTests
{
    private const string Fs00 = "docs/FS/FS-00-architecture.md";

    /// <summary>The FS-00 §2 row whose value is stamped onto every assembly.</summary>
    private const string ProductRow = "Product (this engine)";

    /// <summary>The FS-00 §2 row that fixes the two package ids.</summary>
    private const string NuGetRow = "NuGet packages";

    /// <summary>The package ids FS-00 §2's NuGet row names.</summary>
    private static readonly string[] LivePackageIds = ["Rendlio.Sheets", "Rendlio.Sheets.Tool"];

    /// <summary>
    /// The retired tool id, as a pattern rather than a literal so that <c>Rendlio.Tools.*</c> — the
    /// internal namespace of <c>tools/</c>, which is not a package and is not renamed — cannot
    /// match. Stated here rather than derived: nothing in the live convention still records what
    /// the ids used to be, which is the point of the sweep.
    /// </summary>
    /// <remarks>
    /// The retired library id was the bare brand, which cannot be swept for — "Rendlio" is the
    /// namespace root, the binary name, the org and the domain. So this catches the half that can
    /// be caught, and the pin below catches a NuGet row that stops naming the live ids at all.
    /// </remarks>
    private static readonly Regex RetiredToolId = new(@"\bRendlio\.Tool\b", RegexOptions.None);

    [Fact]
    public void Directory_build_props_declares_the_product_name_section_2_fixes()
    {
        string expected = SectionTwoRowValue(ProductRow);

        // Self-check: an unparsed row would compare two empty strings and hold for any props file.
        Assert.False(
            string.IsNullOrWhiteSpace(expected),
            $"{Fs00} §2 has no '{ProductRow}' row, so this comparison has no oracle.");

        var props = XDocument.Load(Path.Combine(RepoRoot(), "Directory.Build.props"));
        string[] declared =
            [.. props.Descendants("Product").Select(element => element.Value.Trim())];

        Assert.Equal([expected], declared);
    }

    [Fact]
    public void The_product_name_in_the_props_reaches_the_compiled_assembly()
    {
        // The props file is one half; that MSBuild actually applies it is the other. A project or
        // an intermediate Directory.Build.props can set its own <Product>, and the value that
        // ships is the one on the assembly, not the one at the repo root.
        string expected = SectionTwoRowValue(ProductRow);
        string? stamped = typeof(Fs00PackagingIdentityTests).Assembly
            .GetCustomAttribute<AssemblyProductAttribute>()?.Product;

        Assert.Equal(expected, stamped);
    }

    [Fact]
    public void Section_2_names_the_live_package_ids()
    {
        string row = SectionTwoRowValue(NuGetRow);

        foreach (string id in LivePackageIds)
        {
            Assert.True(
                row.Contains($"`{id}`", StringComparison.Ordinal),
                $"{Fs00} §2's '{NuGetRow}' row no longer names `{id}`. The row is the oracle the "
                    + "sweep below is measured against; a row that stops naming the live ids would "
                    + "leave the sweep asserting only that the retired ones are absent, which an "
                    + "empty repo also satisfies.");
        }
    }

    [Fact]
    public void No_build_file_names_a_retired_package_id()
    {
        string[] offenders =
        [
            .. BuildFiles()
                .Where(file => RetiredToolId.IsMatch(File.ReadAllText(file.Path)))
                .Select(file => file.Relative)
                .Order(StringComparer.Ordinal),
        ];

        Assert.True(
            offenders.Length == 0,
            $"{string.Join(", ", offenders)} still name(s) the retired NuGet id `Rendlio.Tool`. "
                + $"{Fs00} §2 fixes the package ids as {string.Join(" and ", LivePackageIds)}, with "
                + "no aliases. These are the files that decide what is packed and under which id — "
                + "the props comment beside `IsPackable` is what a maintainer reads when they opt a "
                + "project in — so a retired id here is an instruction to publish under a name the "
                + "naming table does not have.");
    }

    /// <summary>
    /// The build files that can carry a package id: the two identity props files, the central
    /// package pins, every project file, and the release workflow that runs <c>dotnet pack</c>.
    /// </summary>
    /// <returns>Absolute path and repo-relative path for each.</returns>
    private static IEnumerable<(string Path, string Relative)> BuildFiles()
    {
        string root = RepoRoot();

        string[] named =
        [
            "Directory.Build.props",
            Path.Combine("src", "Directory.Build.props"),
            "Directory.Packages.props",
            Path.Combine(".github", "workflows", "release.yml"),
        ];

        foreach (string relative in named)
        {
            string path = Path.Combine(root, relative);
            if (File.Exists(path))
            {
                yield return (path, relative.Replace(Path.DirectorySeparatorChar, '/'));
            }
        }

        foreach (string path in Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, path);
            string[] segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            // Generated copies under bin/ and obj/ are build output, not sources anybody edits.
            if (segments.Contains("bin", StringComparer.OrdinalIgnoreCase)
                || segments.Contains("obj", StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            yield return (path, relative.Replace(Path.DirectorySeparatorChar, '/'));
        }
    }

    /// <summary>The value cell of one row of FS-00 §2's naming table, with markdown bold stripped.</summary>
    /// <param name="thing">The row's "Thing" cell, verbatim.</param>
    /// <returns>The value cell, or the empty string when §2 has no such row.</returns>
    private static string SectionTwoRowValue(string thing)
    {
        string[] lines = File.ReadAllText(
                Path.Combine(RepoRoot(), Fs00.Replace('/', Path.DirectorySeparatorChar)))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');

        int start = Array.FindIndex(lines, line => line.StartsWith("## 2. ", StringComparison.Ordinal));
        Assert.True(start >= 0, $"{Fs00} has no '## 2.' heading.");

        int end = Array.FindIndex(lines, start + 1, line => line.StartsWith("## ", StringComparison.Ordinal));
        Assert.True(end > start, $"{Fs00} §2 is now the last section, so its bounds are the rest of the file.");

        foreach (string line in lines[(start + 1)..end])
        {
            string[] cells = line.Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length == 4 && string.Equals(cells[1], thing, StringComparison.Ordinal))
            {
                return cells[2].Replace("**", string.Empty, StringComparison.Ordinal).Trim();
            }
        }

        return string.Empty;
    }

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
}
