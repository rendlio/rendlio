using System.Text.RegularExpressions;

namespace Rendlio.Layout.Tests;

/// <summary>
/// Every test a CF fixture's README names by <c>Class.Method</c> exists and is declared where the
/// README says it is.
/// </summary>
/// <remarks>
/// <para><b>Why these citations are load-bearing.</b> A CF fixture README is where the reason for an
/// absent artefact is recorded — six of them now say there is no golden <c>expected.ir.json</c> and
/// name the test that stands in for it while FS-03's pagination is missing. That naming is the whole
/// of the substitute's traceability: a reader who wants to know what is actually pinned has the
/// method name and nothing else. Rename the method and the README points at nothing, silently, and
/// every other assertion in this assembly stays green — <c>Fs04FixtureWiringTests</c> checks that a
/// README exists and what numbers it prints, never that a name in it resolves.</para>
/// <para><b>Source text and not reflection, because the citations cross assemblies.</b>
/// <c>CF/data-bar-classic</c> cites <c>DataBarClassicDefaultsFixtureTests</c>, which lives in
/// <c>Rendlio.Ooxml.Tests</c> — an assembly this one does not reference and a reflection sweep here
/// cannot see. A census that resolved types would therefore have to either report that citation
/// missing or exclude it, and excluding the one citation that spans a project boundary would drop
/// the only one whose target can move without any of this assembly's files changing.</para>
/// <para><b>A declaration, not a mention.</b> The method is looked for as a <c>public void</c>
/// declaration rather than as a substring: the file a citation names is also the file most likely to
/// discuss the method in a comment, so a <c>Contains</c> would keep passing for a method whose
/// declaration had gone and whose remarks still spoke of it.</para>
/// </remarks>
public sealed partial class CfFixtureReadmeCitationTests
{
    [Fact]
    public void Every_test_a_CF_fixture_README_names_is_declared_where_it_says_it_is()
    {
        var cited = new SortedSet<string>(StringComparer.Ordinal);

        foreach (string fixture in CfFixtureNames.All)
        {
            // ReadAllText and not a probe-then-read: a fixture whose README is gone is
            // Fs04FixtureWiringTests' finding, and swallowing it here would turn this census into
            // one that quietly reads fewer files than it claims.
            string readme = File.ReadAllText(
                Path.Combine(LayoutRepoPaths.Fixture(fixture), "README.md"));

            foreach (Match match in Citation().Matches(readme))
            {
                cited.Add($"{match.Groups["type"].Value}.{match.Groups["method"].Value}");
            }
        }

        // The census's own non-vacuity, and the only thing that can state it: a pattern that had
        // stopped matching would leave every assertion below true of nothing and this class green
        // while the READMEs drifted freely.
        cited.ShouldNotBeEmpty();

        var unresolved = new List<string>();

        foreach (string citation in cited)
        {
            int dot = citation.IndexOf('.', StringComparison.Ordinal);
            string type = citation[..dot];
            string method = citation[(dot + 1)..];

            string[] files =
            [
                .. Directory
                    .EnumerateFiles(
                        Path.Combine(LayoutRepoPaths.Root, "tests"),
                        $"{type}.cs",
                        SearchOption.AllDirectories)
                    .Where(static path => !Generated(path)),
            ];

            if (files.Length != 1
                || !Declarations(File.ReadAllText(files[0])).Contains(method, StringComparer.Ordinal))
            {
                unresolved.Add(citation);
            }
        }

        // The citations themselves rather than a count, so a failure names the README line to fix.
        unresolved.ShouldBeEmpty();
    }

    /// <summary>The <c>public void</c> test methods one source file declares.</summary>
    private static IEnumerable<string> Declarations(string source) =>
        Declaration().Matches(source).Select(static match => match.Groups["name"].Value);

    /// <summary>A build artefact rather than a source file — <c>obj</c>'s generated companions.</summary>
    /// <remarks>
    /// The enumeration is recursive because the test assemblies are several directories, and a
    /// recursive one reaches each project's <c>bin</c> and <c>obj</c>. Nothing there is ever the file
    /// a README means, and a generated file carrying the searched name would make a citation resolve
    /// against something no one wrote.
    /// </remarks>
    private static bool Generated(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    /// <summary>
    /// A <c>Class.Method</c> naming a test — a type name ending <c>Tests</c>, then a member.
    /// </summary>
    /// <remarks>
    /// The method group requires an initial capital, which is what keeps a file path out of the
    /// census: <c>tests/Rendlio.Layout.Tests/DxfMergeFixtureTests.cs</c> ends in a lower-case
    /// extension and is a path a README prints often, while every test method in this repository is
    /// PascalCase by the naming rule <c>.editorconfig</c> makes an error.
    /// </remarks>
    [GeneratedRegex(
        @"\b(?<type>[A-Z][A-Za-z0-9]*Tests)\.(?<method>[A-Z][A-Za-z0-9_]*)\b",
        RegexOptions.CultureInvariant)]
    private static partial Regex Citation();

    /// <summary>A <c>public void</c> method declaration, which is every test method's shape here.</summary>
    [GeneratedRegex(
        @"^[ \t]*public[ \t]+(?:static[ \t]+)?void[ \t]+(?<name>[A-Za-z0-9_]+)[ \t]*\(",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Declaration();
}
