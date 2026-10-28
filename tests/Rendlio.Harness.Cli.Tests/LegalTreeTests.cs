namespace Rendlio.Harness.Cli.Tests;

/// <summary>
/// The two committed legal trees FS-13 §1.5 step 1 and §1.6 name: <c>legal/permissions/</c>, where
/// the evidence intake runs on lives, and <c>legal/deletions/</c>, where the KILL clause is
/// discharged.
/// </summary>
/// <remarks>
/// <para>Asserted rather than assumed because both are load-bearing and neither is code. `harness
/// intake` refuses a file whose <c>permissionRef</c> names nothing under the repo root, so a missing
/// <c>legal/permissions/</c> would make the check unsatisfiable rather than strict — every
/// contributed file refused, for a reason that names the sidecar instead of the tree.</para>
/// <para>What is <em>not</em> asserted is any content of an evidence document. There is none to
/// assert: nothing in this repo authors one, and a fixture that looked like a permission grant is
/// the one thing this tree must never carry.</para>
/// </remarks>
public sealed class LegalTreeTests
{
    private const string Permissions = "legal/permissions";

    private const string Deletions = "legal/deletions";

    [Theory]
    [InlineData(Permissions)]
    [InlineData(Deletions)]
    public void The_tree_exists_and_documents_itself(string tree)
    {
        string directory = Absolute(tree);

        Directory.Exists(directory).ShouldBeTrue(
            $"{tree}/ is named by FS-13 §1.5 step 1 and §1.6; intake checks paths that resolve into it.");
        File.Exists(Path.Combine(directory, "README.md")).ShouldBeTrue(
            $"{tree}/README.md states what belongs there and that its entries are human work.");
    }

    [Theory]
    [InlineData(Permissions)]
    [InlineData(Deletions)]
    public void The_tree_carries_documentation_and_nothing_else(string tree)
    {
        // No workbook, no PDF, no placeholder grant. The corpus never enters git (FS-13 §1.1), and a
        // committed document that read as evidence would be evidence nobody granted.
        string[] unexpected =
        [
            .. Directory
                .EnumerateFiles(Absolute(tree), "*", SearchOption.AllDirectories)
                .Where(path => !string.Equals(
                    Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase))
                .Select(path => Path.GetRelativePath(TestCorpus.RepoRoot, path)
                    .Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal),
        ];

        unexpected.ShouldBeEmpty();
    }

    [Fact]
    public void The_permissions_readme_records_the_two_clauses_every_grant_is_subject_to()
    {
        // FS-13 §1.6. A contributor is entitled to know both at the moment they grant permission, so
        // they are written where the grant is filed rather than only in the FS.
        string readme = Read(Permissions);

        readme.ShouldContain("KILL clause");
        readme.ShouldContain("30 calendar days");
        readme.ShouldContain("legal/deletions/");
        readme.ShouldContain("Re-consent");
        readme.ShouldContain("competitor benchmarking");
    }

    [Fact]
    public void The_deletions_readme_records_what_a_deletion_record_has_to_say()
    {
        string readme = Read(Deletions);

        readme.ShouldContain("file id");
        readme.ShouldContain("deletion date");
        readme.ShouldContain("operator");
        readme.ShouldContain("spec/corpus-confidential-index.yaml");
    }

    [Theory]
    [InlineData(Permissions)]
    [InlineData(Deletions)]
    public void Both_readmes_say_the_tree_is_human_work(string tree)
    {
        // The rule with no override: the tool checks evidence and never authors it. Written down
        // where somebody looking at the tree will read it, not only in the code that obeys it.
        Read(tree).ShouldContain("human work");
    }

    private static string Read(string tree) => File.ReadAllText(Path.Combine(Absolute(tree), "README.md"));

    private static string Absolute(string tree) =>
        Path.Combine(TestCorpus.RepoRoot, tree.Replace('/', Path.DirectorySeparatorChar));
}
