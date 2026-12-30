using System.Xml.Linq;
using Rendlio.Tools.LicenceGate;

namespace LicenceGate.Tests;

/// <summary>
/// ADR-001's containment rule, made a gate. PdfSharp is the M1 PDF emitter behind
/// <c>IPdfEmitter</c>, and the ADR confines it to <c>src/Rendlio.Render.Pdf</c>: no PdfSharp type
/// appears in a signature or a <c>using</c> anywhere else, so the engine targets the interface and
/// the library stays swappable at M4.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why here and not in the gate itself.</b> <c>spec/dependency-policy.json</c>'s PDFsharp row
/// says the quiet part outright — "ADR-001 also confines PdfSharp *types* to
/// <c>src/Rendlio.Render.Pdf</c>; that is a type-visibility rule this gate cannot see, so it stays a
/// review rule." A review rule survives exactly as long as the person who happens to remember it. These
/// tests are the half the gate cannot see, run in the suite that owns the other half.
/// </para>
/// <para>
/// <b>The reference is in the tree, and this guard was written before it.</b> Adding it used to
/// red the dependency gate over the transitive packages PdfSharp's nuspec makes mandatory, and
/// ADR-001 Addendum A §A.7's ruling (RE-823) moved the pins and widened the rows so it does not;
/// RE-689 then took it, in <c>src/Rendlio.Render.Pdf</c>. So the first test below is no longer a
/// check over an empty set — it walks the project files, finds the one project ADR-001 allows, and
/// asserts that nothing else holds the reference. Writing it ahead of the reference was the point:
/// a guard added in the same change as the thing it guards is a guard nobody ever saw fail.
/// <see cref="The_containment_rule_is_anchored_to_a_package_that_exists"/> is what
/// keeps it from going vacuous by drift — the pin and the policy row are checked to still name the
/// id these tests search for.
/// </para>
/// </remarks>
public sealed class PdfSharpContainmentTests
{
    /// <summary>The package id, as <c>Directory.Packages.props</c> and the policy both spell it.</summary>
    private const string PackageId = "PDFsharp";

    /// <summary>The root namespace every PdfSharp type sits under.</summary>
    private const string RootNamespace = "PdfSharp";

    /// <summary>The one project ADR-001 lets take the reference.</summary>
    private const string ContainedProject = "src/Rendlio.Render.Pdf";

    /// <summary>
    /// The .NET library, which compiles the sources of <see cref="ContainedProject"/> into its one assembly
    /// (FS-14 §2) and needs the package for them. Its own sources open the namespace no more than any
    /// other's do, which the second test holds.
    /// </summary>
    private const string Library = "src/Rendlio.Sheets";

    [Fact]
    public void Only_the_contained_project_may_reference_the_package()
    {
        // The reference itself. A PackageReference anywhere else puts PdfSharp's types in that
        // project's compile-time surface, which is the whole of what ADR-001 forbids.
        string[] referencing =
        [
            .. ProjectFiles()
                .Where(HasPdfSharpReference)
                .Select(DirectoryOf)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];

        referencing
            .Where(project => project is not (ContainedProject or Library))
            .ShouldBeEmpty(
                $"ADR-001 confines {PackageId} to {ContainedProject}: the engine targets IPdfEmitter "
                + "so the library stays swappable at M4 (ADR-001 'Swap triggers'). Take the payload "
                + "through the interface instead of the package.");
    }

    [Fact]
    public void No_source_outside_the_contained_project_opens_a_PdfSharp_namespace()
    {
        // The type half of the rule, which the reference check alone does not cover: a project that
        // reached PdfSharp through a transitive project reference rather than its own PackageReference
        // would pass above and still name the types.
        //
        // Matched on `using` directives rather than on the word anywhere, because the word is all
        // over this repository's prose — ADR-001, FS-07 §2 and several doc comments name the library
        // deliberately. A directive is the first token of its line; a doc comment's line starts with
        // `///`. So the scan reads code and not commentary.
        string[] offenders =
        [
            .. SourceFiles()
                .Where(file => !IsContained(DirectoryOf(file)))
                .Where(OpensPdfSharpNamespace)
                .Order(StringComparer.Ordinal),
        ];

        offenders.ShouldBeEmpty(
            $"ADR-001 confines {PackageId} *types* to {ContainedProject}; these files open the "
            + "namespace elsewhere. FS-07 §1 states the seam in terms of Rendlio.Ir types precisely "
            + "so no caller needs one.");
    }

    [Fact]
    public void The_containment_rule_is_anchored_to_a_package_that_exists()
    {
        // Non-vacuity. Both tests above search for a literal id, and an id that stopped matching
        // reality — a rename, a re-cased pin, a policy row dropped — would empty them into a
        // permanent green. This is what fails instead.
        IEnumerable<string> pinned = XDocument
            .Load(Path.Combine(RepoRoot.Path, Message.PinsRelativePath))
            .Descendants()
            .Where(element => string.Equals(element.Name.LocalName, "PackageVersion", StringComparison.Ordinal))
            .Select(element => element.Attribute("Include")?.Value ?? string.Empty);

        pinned.ShouldContain(
            PackageId,
            $"the containment tests in this file search for '{PackageId}'; if the pin is spelled "
            + "differently they search for nothing and pass forever");

        PolicyPackage entry = PolicyLoader.Load(RepoRoot.Path).Policy
            .ShouldNotBeNull()
            .Find(PackageId)
            .ShouldNotBeNull($"{PackageId} must keep its spec/dependency-policy.json row");

        entry.Why.ShouldNotBeNull();
        entry.Why.ShouldContain(
            ContainedProject,
            Case.Sensitive,
            "the policy row is where the containment rule is written down for a reader of the "
            + "dependency graph; these tests are what enforce it");
    }

    [Fact]
    public void The_contained_project_exists_and_the_scans_reach_it()
    {
        // The other half of non-vacuity: a moved or renamed project would make the allowlist name a
        // path nothing matches, and both scans would then be asserting over the wrong tree.
        Directory.Exists(Path.Combine(RepoRoot.Path, "src", "Rendlio.Render.Pdf")).ShouldBeTrue();

        List<string> projects = ProjectFiles();
        projects.Select(DirectoryOf).ShouldContain(ContainedProject);
        projects.Count.ShouldBeGreaterThan(20, "the csproj walk stopped finding the repo's projects");

        SourceFiles()
            .Select(DirectoryOf)
            .ShouldContain(ContainedProject, "the source walk stopped reaching the contained project");
    }

    [Theory]

    // Every spelling that opens the namespace. The last three are the ones a pair of StartsWith
    // calls misses, and an alias is the shape a rule like this actually gets worked around by.
    [InlineData("using PdfSharp;", true)]
    [InlineData("using PdfSharp.Pdf;", true)]
    [InlineData("global using PdfSharp.Drawing;", true)]
    [InlineData("using static PdfSharp.Pdf.PdfDocument;", true)]
    [InlineData("using Doc = PdfSharp.Pdf.PdfDocument;", true)]
    [InlineData("using var document = PdfSharp.Pdf.PdfReader.Open(path);", true)]

    // And what must stay out. The prose rows are load bearing: ADR-001, FS-07 §2 and several doc
    // comments name the library deliberately, and a scan that read commentary would report the
    // documentation of the rule as a breach of it.
    [InlineData("using Rendlio.Ir;", false)]
    [InlineData("using PdfSharpen.Tools;", false)]
    [InlineData("/// PdfSharp supplies object/xref/serialisation infrastructure (FS-07 §2).", false)]
    [InlineData("// using PdfSharp.Pdf;", false)]
    public void The_scan_reads_a_using_in_every_form_and_no_prose(string line, bool opensIt) =>
        NamesPdfSharpAfterUsing(line).ShouldBe(
            opensIt,
            $"the containment scan reads '{line}' the wrong way, and the file walk above can only "
            + "report what this decides");

    /// <summary>
    /// Whether a repo-relative directory is the contained project or lives inside it.
    /// </summary>
    /// <remarks>
    /// A prefix test alone would also admit a sibling whose name merely starts the same way — a
    /// future <c>src/Rendlio.Render.PdfA</c> would inherit the exemption without anyone deciding it
    /// should. The boundary is the separator.
    /// </remarks>
    /// <param name="directory">The directory, forward-slashed.</param>
    /// <returns>Whether ADR-001 lets it name PdfSharp.</returns>
    private static bool IsContained(string directory) =>
        string.Equals(directory, ContainedProject, StringComparison.Ordinal)
        || directory.StartsWith(ContainedProject + "/", StringComparison.Ordinal);

    /// <summary>Whether a project file takes a <c>PackageReference</c> on the package.</summary>
    /// <param name="projectFile">Absolute path to a <c>*.csproj</c>.</param>
    /// <returns>Whether it references it.</returns>
    private static bool HasPdfSharpReference(string projectFile) => XDocument
        .Load(projectFile)
        .Descendants()
        .Where(element => string.Equals(element.Name.LocalName, "PackageReference", StringComparison.Ordinal))
        .Any(element => string.Equals(
            element.Attribute("Include")?.Value,
            PackageId,
            StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a source file opens a PdfSharp namespace with a <c>using</c> directive.</summary>
    /// <param name="sourceFile">Absolute path to a <c>*.cs</c>.</param>
    /// <returns>Whether it does.</returns>
    private static bool OpensPdfSharpNamespace(string sourceFile) => File
        .ReadLines(sourceFile)
        .Select(line => line.Trim())
        .Any(NamesPdfSharpAfterUsing);

    /// <summary>Whether one trimmed line is a <c>using</c> that names a PdfSharp namespace.</summary>
    /// <remarks>
    /// <para>
    /// Four spellings reach the same types and all four begin the line with <c>using</c>: the plain
    /// <c>using PdfSharp.Pdf;</c>, its <c>global</c> form, <c>using static PdfSharp.Pdf.X;</c> and
    /// the alias <c>using X = PdfSharp.Pdf.PdfDocument;</c>. The last two are why this is not a
    /// pair of <c>StartsWith</c> calls — an alias hides the namespace behind its own name, which is
    /// precisely the shape a containment rule gets worked around by. A <c>using var</c> declaration
    /// whose initializer names the namespace matches too, and should: that file names the type.
    /// </para>
    /// <para>
    /// <b>What is out of scope:</b> a fully-qualified <c>PdfSharp.Pdf.PdfDocument</c> written inline
    /// with no directive at all. It is legal C# and finding it needs a parse rather than a line
    /// scan; this is a line scan, so this test is the directive half of the type rule and not the
    /// whole of it. The reference check above is what covers the ordinary route to one.
    /// </para>
    /// </remarks>
    /// <param name="line">The trimmed line.</param>
    /// <returns>Whether it names the namespace.</returns>
    private static bool NamesPdfSharpAfterUsing(string line)
    {
        ReadOnlySpan<char> rest = line.AsSpan();
        if (rest.StartsWith("global ", StringComparison.Ordinal))
        {
            rest = rest["global ".Length..];
        }

        if (!rest.StartsWith("using ", StringComparison.Ordinal))
        {
            return false;
        }

        rest = rest["using ".Length..].TrimStart();
        if (rest.StartsWith("static ", StringComparison.Ordinal))
        {
            rest = rest["static ".Length..].TrimStart();
        }

        int equals = rest.IndexOf('=');
        if (equals >= 0)
        {
            rest = rest[(equals + 1)..].TrimStart();
        }

        if (!rest.StartsWith(RootNamespace, StringComparison.Ordinal))
        {
            return false;
        }

        // The boundary is the point: a future unrelated `PdfSharpen` would otherwise inherit a rule
        // written for this library, and a rule that fires on the wrong thing is one people learn to
        // suppress.
        char next = rest.Length > RootNamespace.Length ? rest[RootNamespace.Length] : ';';
        return next is '.' or ';';
    }

    /// <summary>Every <c>*.csproj</c> in the working tree, build output excluded.</summary>
    /// <returns>Absolute paths.</returns>
    private static List<string> ProjectFiles() => Walk(RepoRoot.Path, "*.csproj");

    /// <summary>Every <c>*.cs</c> in the working tree, build output excluded.</summary>
    /// <returns>Absolute paths.</returns>
    private static List<string> SourceFiles() => Walk(RepoRoot.Path, "*.cs");

    /// <summary>The repo-relative, forward-slashed directory a file sits in.</summary>
    /// <param name="absolutePath">The file.</param>
    /// <returns>Its directory, relative to the repository root.</returns>
    private static string DirectoryOf(string absolutePath) =>
        Path.GetRelativePath(RepoRoot.Path, Path.GetDirectoryName(absolutePath)!)
            .Replace(Path.DirectorySeparatorChar, '/');

    private static List<string> Walk(string directory, string pattern)
    {
        var found = new List<string>(Directory.EnumerateFiles(directory, pattern));
        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            // RepoScanner's own set, not a copy of it: its doc comment says it is shared "so the two
            // walks cannot come to disagree about what is part of the repo", and a containment scan
            // that skipped a directory the gate reads would be a third opinion on the same question.
            if (!RepoScanner.SkippedDirectories.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
            {
                found.AddRange(Walk(child, pattern));
            }
        }

        return found;
    }
}
