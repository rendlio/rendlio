using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rendlio.Cli.Tests;

/// <summary>
/// The four records ADR-012 leaves behind, and the invariants that keep them agreeing. FS-13 §3
/// step 2's rasteriser is <c>PDFtoImage</c>: pinned in <c>Directory.Packages.props</c>, attested in
/// <c>spec/dependency-policy.json</c>, enumerated component-by-component in the ADR, and scoped to
/// the projects that resolve it and nothing else — <c>tests/Rendlio.Harness.Pipeline</c>, the five
/// harness projects that reach it, and since RE-1099 the one ENGINE test project that rasterises a
/// PDF for FS-07's <c>PNG/pdf-raster-agreement</c> row.
/// <para>
/// <c>PdfPig</c>, ADR-007's PDF reader, is scoped by the same machinery and to a strictly smaller
/// set: it is declared alongside the rasteriser but <c>PrivateAssets="all"</c>, so it stops inside
/// the <c>tests/Rendlio.Harness*</c> family FS-12 §15.6 contains it to. RE-624 measured the two as
/// one closure, correctly, while they were one set; they are two now, and two rows is what says so.
/// A third row reads the records that state that family in prose — the pins file,
/// <c>build.yml</c>'s gate-step comment and <c>tests/Rendlio.Harness.Pipeline/README.md</c> — because
/// the split left all three of them defining the reader's scope as the rasteriser's closure, and
/// nothing executable could see it.
/// </para>
/// <para>
/// Only some of that is reachable by <c>tools/licence-gate</c>, which is the whole reason this
/// suite exists. The chain resolves now, so DEP008 holds the policy list from the lock files and
/// the nuspec cross-check (DEP011/DEP013) applies — but <c>evidence</c> is an opaque string to the
/// gate, a version quoted in an ADR or an FS module is opaque to everything, and
/// <c>IsPackable</c> is invisible to it: a packable project added to <c>projects</c> would satisfy
/// the gate and turn ADR-012's whole duty table live in silence.
/// </para>
/// <para>
/// So the version is READ from the pins file and every other record is asserted to quote *it*,
/// rather than any of them being asserted against a literal. Moving off 5.1.1 stays a one-line pin
/// edit — the reason it is 5.1.1 rather than the latest is that <c>PDFtoImage</c>'s SkiaSharp floor
/// is repo-wide under <c>CentralPackageTransitivePinningEnabled</c>, so 5.3.0+ would bump a shipping
/// engine dependency 3.x → 4.x — and the failure here names each document still carrying the old
/// number instead of leaving three lying records behind.
/// </para>
/// <para>
/// Lives in this project for the reason <see cref="AdrNumberingTests"/> does: a repo-wide invariant
/// spanning the pins file, the policy file, an ADR and an FS module belongs to no single library.
/// </para>
/// </summary>
public sealed class Adr012RasteriserPinTests
{
    private const string Adr = "docs/adr/012-pdfium-rasteriser-licence-chain.md";
    private const string Fs13 = "docs/FS/FS-13-corpus-oracle-harness.md";
    private const string Policy = "spec/dependency-policy.json";
    private const string Pins = "Directory.Packages.props";

    /// <summary>The project the FS-13 §Fixtures HARNESS pairs and the byte factories live in.</summary>
    private const string Harness = "tests/Rendlio.Harness";

    /// <summary>
    /// The project that holds the rasteriser's <c>PackageReference</c> — the root of the chain's
    /// graph, and the only project in it that names PDFtoImage.
    /// </summary>
    private const string Pipeline = "tests/Rendlio.Harness.Pipeline";

    /// <summary>
    /// The pdfium natives the rasteriser loads. One <c>pdfium-binaries</c> commit builds all three,
    /// so they move together or the chain's evidence describes a build that was never shipped.
    /// </summary>
    private static readonly string[] Natives =
        ["bblanchon.PDFium.Linux", "bblanchon.PDFium.Win32", "bblanchon.PDFium.macOS"];

    /// <summary>The engine test project FS-07's <c>PNG/pdf-raster-agreement</c> row rasterises in.</summary>
    private const string PngTests = "tests/Rendlio.Render.Png.Tests";

    /// <summary>The FS-13 §3 step 4/5 PDF reader — ADR-007's package, not ADR-012's.</summary>
    private const string Reader = "PdfPig";

    /// <summary>
    /// The records that DEFINE the reader's scope, as opposed to narrating how it got there. Each
    /// carries one <c>PdfPig scope:</c> line, and
    /// <see cref="The_records_that_state_the_readers_scope_name_the_family_the_policy_enforces"/>
    /// holds every one of them to <see cref="Policy"/>. FS-12 §15.6 is the fourth such record and is
    /// pinned in the licence lane instead, which is the assembly that can read the gate it
    /// specifies.
    /// </summary>
    private static readonly string[] ReaderScopeRecords =
    [
        Pins,
        ".github/workflows/build.yml",
        "tests/Rendlio.Harness.Pipeline/README.md",
    ];

    /// <summary>
    /// The one spelling those records state the scope in. Backticks are optional because Markdown
    /// wants them and a YAML comment does not; the glob is captured with the path so the assertion
    /// can tell a family from a bare directory.
    /// </summary>
    private static readonly Regex ReaderScope =
        new(@"PdfPig scope: `?(tests/[A-Za-z0-9.*/-]+)`?", RegexOptions.None);

    /// <summary>
    /// The ids ADR-012 brought into the tree. <c>PDFtoImage</c> is the only one any project names;
    /// the other five arrive under it and therefore resolve wherever it does, which is why one
    /// closure answers for all six.
    /// </summary>
    private static readonly string[] PdfiumChain =
    [
        "PDFtoImage",
        "SkiaSharp.NativeAssets.WebAssembly",
        "Sungaila.PDFium.BlazorWebAssembly",
        .. Natives,
    ];

    [Fact]
    public void Every_record_of_the_rasteriser_version_quotes_the_pin()
    {
        string pin = PinnedVersion("PDFtoImage");

        // The ADR titles itself after the version it decided, so a bump that misses the document
        // leaves the decision named for a version the tree no longer pins.
        Assert.Contains(pin, Line(Adr, "# ADR-012"), StringComparison.Ordinal);

        // The evidence field names the nuspec the licence was read from. A stale version there is
        // an attestation against a file nobody opened.
        Assert.Contains($"nuspec {pin}:", Evidence("PDFtoImage"), StringComparison.Ordinal);

        // FS-13 §3 step 2 is the normative renderer sentence the diff pipeline is built from.
        Assert.Contains(pin, Step2(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_pdfium_natives_are_pinned_as_one_build_and_the_records_quote_it()
    {
        string[] versions = [.. Natives.Select(PinnedVersion).Distinct(StringComparer.Ordinal)];

        Assert.True(
            versions.Length == 1,
            "the three bblanchon.PDFium.* natives come from one pdfium-binaries commit and are "
            + $"pinned as one build; {Pins} now pins {versions.Length} different versions "
            + $"({string.Join(", ", versions)}), so ADR-012's per-component table describes a "
            + "build this tree does not use.");

        foreach (string native in Natives)
        {
            Assert.Contains($"nuspec {versions[0]}:", Evidence(native), StringComparison.Ordinal);
        }

        // A pdfium bump can move antialiasing by a pixel, so it re-baselines the whole FS-13 corpus
        // diff. The ADR is where that consequence is written down; it has to name the version.
        Assert.Contains(versions[0], Read(Adr), StringComparison.Ordinal);
    }

    [Fact]
    public void The_WebAssembly_satellite_tracks_the_engine_SkiaSharp_pin()
    {
        // The satellite arrives with PDFtoImage 5.1.1, whose non-browser dependency group is not
        // yet split. Central transitive pinning means one SkiaSharp version for the whole tree, so
        // a satellite pinned away from SkiaSharp itself is a resolution conflict waiting for the
        // first restore that resolves it — and the version decision in ADR-012 is precisely about
        // not letting a harness-only package dictate the engine's SkiaSharp.
        Assert.Equal(PinnedVersion("SkiaSharp"), PinnedVersion("SkiaSharp.NativeAssets.WebAssembly"));
    }

    /// <summary>
    /// Every id in the pdfium chain is scoped to the same list, and that list is the whole of the
    /// rasteriser's project graph — no wider, and no narrower.
    /// </summary>
    /// <remarks>
    /// <para>`projects-only` naming exactly the closure is what makes every attribution duty in
    /// ADR-012's table a duty of redistribution we never incur. `none` or `not-in-src` would both
    /// still admit pdfium into a `tools/**` graph, and DEP008 is silent *inside* the list — so the
    /// restriction's FORM is the containment, not the prose around it.</para>
    /// <para>The list is asserted against <see cref="ResolutionClosure"/> rather than against a
    /// literal, because a literal here and a reference graph over there is two records of one fact.
    /// One entry too many is a widening nothing would have caught; one too few is a DEP008 on the
    /// next restore.</para>
    /// <para>Only <c>PDFtoImage</c> is named by a project; the other five arrive under it, so they
    /// cannot resolve anywhere it does not and one closure answers for all six.</para>
    /// </remarks>
    [Fact]
    public void Every_pdfium_chain_package_is_scoped_to_the_whole_graph_and_nothing_else()
    {
        string[] expected = [.. ResolutionClosure("PDFtoImage").Order(StringComparer.Ordinal)];

        // The chain reaches more than the project that names it, and that IS the change RE-1047
        // made — so a graph that came back as one project would mean the walk stopped finding
        // referrers, not that the containment tightened.
        Assert.Contains(Pipeline, expected);
        Assert.Contains(Harness, expected);
        Assert.True(expected.Length > 2, $"the referrer walk found only {expected.Length} projects");

        foreach (string id in PdfiumChain)
        {
            JsonElement entry = PolicyEntry(id);

            Assert.Equal("projects-only", entry.GetProperty("restriction").GetString());
            Assert.Equal(expected, Projects(entry).Order(StringComparer.Ordinal).ToArray());
        }
    }

    /// <summary>
    /// The reader is scoped to the projects that actually resolve it, which since RE-1099 is a
    /// strictly smaller set than the rasteriser's.
    /// </summary>
    /// <remarks>
    /// <para>RE-624 measured <c>PdfPig</c> by the pdfium row, on the argument that "one closure
    /// asserted once is better than a second row that could drift". That was right while the two
    /// scopes were the same set. They are not any more, and asserting them as one would now be
    /// asserting something false: FS-07's <c>PNG/pdf-raster-agreement</c> row needs the step 2
    /// rasteriser in the same process as both emitters, so <c>tests/Rendlio.Render.Png.Tests</c>
    /// references the pipeline — and FS-12 §15.6 says normatively that the reader "appears only
    /// inside the `tests/Rendlio.Harness*` family's dependency graph". The engine reads no PDF.
    /// So the pipeline marks its <c>PdfPig</c> reference <c>PrivateAssets="all"</c> and the reader
    /// stops at the projects that name it, while the rasteriser follows the new edge.</para>
    /// <para>The subset assertion is what keeps this pair honest in both directions. Drop the
    /// <c>PrivateAssets</c> and the reader's closure grows to the rasteriser's, so the sets stop
    /// being distinct and this reddens; drop the engine test project's edge and they collapse the
    /// other way, which reddens too. Neither can happen quietly, which is the whole reason the two
    /// rows are worth having separately.</para>
    /// </remarks>
    [Fact]
    public void The_reader_is_scoped_more_tightly_than_the_rasteriser_and_stays_inside_the_harness_family()
    {
        string[] reader = [.. ResolutionClosure(Reader).Order(StringComparer.Ordinal)];
        HashSet<string> rasteriser = ResolutionClosure("PDFtoImage");

        JsonElement entry = PolicyEntry(Reader);
        Assert.Equal("projects-only", entry.GetProperty("restriction").GetString());
        Assert.Equal(reader, Projects(entry).Order(StringComparer.Ordinal).ToArray());

        // FS-12 §15.6's clause is held to the policy list by licence-gate.Tests, which reads the
        // prose. What that cannot see is the tree: a directory outside the family would satisfy a
        // reworded clause just as well. This is the half that measures the directories themselves.
        string[] strays = [.. reader.Where(static p => !p.StartsWith(Harness, StringComparison.Ordinal))];
        Assert.True(
            strays.Length == 0,
            "FS-12 §15.6 says PdfPig appears only inside the tests/Rendlio.Harness* family's "
            + "dependency graph, and these projects in its resolution closure are outside that "
            + $"family: {string.Join(", ", strays)}. The engine reads no PDF — if an edge genuinely "
            + "needs the reader outside the harness, the FS clause is what has to change first.");

        // Distinct, and in the direction the containment argument requires: everything that
        // resolves the reader also resolves the rasteriser, and at least one project resolves the
        // rasteriser alone. Equal sets would mean the split stopped existing.
        Assert.True(
            reader.All(rasteriser.Contains) && rasteriser.Count > reader.Length,
            $"the reader resolves in {reader.Length} project(s) and the rasteriser in "
            + $"{rasteriser.Count}; RE-1099 split them because an ENGINE test project needs the "
            + "rasteriser and must not get the reader. Equal sets mean PrivateAssets stopped "
            + "holding or the engine-side edge is gone — the first widens a documented containment, "
            + "the second leaves FS-07's pixel diff with no rasteriser.");

        Assert.Contains(PngTests, rasteriser);
        Assert.DoesNotContain(PngTests, reader);
    }

    /// <summary>
    /// The records that STATE the reader's scope name the family the policy row forms, in one
    /// spelling, so a move of that row cannot leave any of them behind.
    /// </summary>
    /// <remarks>
    /// <para>This claim has now gone stale in silence four times. FS-12 §15.6 read
    /// "<c>tests/Rendlio.Harness</c>'s graph" for the whole commit in which RE-624 widened the row
    /// past that one directory, and got the pin
    /// <c>SupplyChainWiringTests.The_FS_clause_that_specifies_the_gate_names_the_PdfPig_scope_the_policy_enforces</c>
    /// is; then RE-1099 split the reader's scope from the rasteriser's and left the pins file,
    /// <c>build.yml</c>'s gate-step comment and the pipeline README each still defining the reader's
    /// scope AS ADR-012's closure. Three review rounds and a claim-class sweep read past all three,
    /// which is the evidence that the class does not close by looking harder.</para>
    /// <para><b>What carries the anchor.</b> A record that states the reader's CURRENT scope as a
    /// claim about the tree — not one narrating how the scope got there. ADR-007, ADR-012 and the
    /// harness READMEs are the second kind and are deliberately absent: prose that names
    /// <c>tests/Rendlio.Harness</c> alone stays true of the date it names. Membership is therefore a
    /// review obligation, and it is the one thing here no assertion can see; the alternative — a
    /// sweep for every phrasing a scope could be written in — is a universal negative that any
    /// paraphrase walks straight past, which is how these three survived.</para>
    /// <para>The scope is held against the policy row's own common prefix rather than a literal, for
    /// the reason the row above gives: a literal here and a list over there is two records of one
    /// fact. The glob is required while the row lists more than one directory, because a bare
    /// directory name reads as exactly one and one directory's graph does not contain its
    /// siblings'.</para>
    /// </remarks>
    [Fact]
    public void The_records_that_state_the_readers_scope_name_the_family_the_policy_enforces()
    {
        string[] projects = Projects(PolicyEntry(Reader));

        Assert.NotEmpty(projects);

        string family = CommonPrefix(projects);

        foreach (string record in ReaderScopeRecords)
        {
            string[] scopes =
            [
                .. ReaderScope.Matches(Read(record))
                    .Select(static match => match.Groups[1].Value)
                    .Distinct(StringComparer.Ordinal),
            ];

            Assert.True(
                scopes.Length == 1,
                $"{record} should state the reader's scope exactly once, on one line, as "
                + "'PdfPig scope: `tests/…`'. It states "
                + (scopes.Length == 0
                    ? "none — the line was dropped, reworded, or wrapped across two lines, and each "
                        + "of those puts this record back to describing the scope in prose that "
                        + "nothing checks"
                    : $"{scopes.Length} different ones: {string.Join(", ", scopes)}"));

            Assert.True(
                string.Equals(scopes[0].TrimEnd('*'), family, StringComparison.Ordinal),
                $"{record} scopes the reader to '{scopes[0]}', and {Policy}'s `projects` row for it "
                + $"forms the family '{family}'. Whichever of the two moved, the record is now "
                + "either narrower than the gate enforces — documenting a containment nothing "
                + "holds — or wider, which asserts nothing. The policy row is the requirement: "
                + "reword the record to name the family that row forms, and do not enumerate its "
                + "members there. Note it is ADR-012's closure only by coincidence of the moment — "
                + "since RE-1099 it is a strict subset — so a record that defines the reader's "
                + "scope by pointing at that closure is exactly what this row refuses.");

            if (projects.Length > 1)
            {
                Assert.EndsWith("*", scopes[0], StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// Nothing in the rasteriser's or the reader's project graph packs, and nothing in either is an
    /// engine project.
    /// </summary>
    /// <remarks>
    /// <para>This is the load-bearing half of ADR-012's "we owe nothing today", and RE-1047 is why
    /// it is phrased this way. The ADR used to rest it on "no project has a
    /// <c>ProjectReference</c> to <c>tests/Rendlio.Harness</c>" — true while the rasteriser lived
    /// in an xUnit assembly, and no longer the question, because FS-13 §7's <c>score</c> verb has
    /// to reach the §3 pipeline and the pipeline is now a library that verb references. Referrers
    /// exist by design.</para>
    /// <para>What still has to hold is what the duties are duties *of*: redistribution. A referrer
    /// only matters if it ships. So the closure is walked and every project in it is asserted
    /// <c>IsPackable=false</c> and outside <c>src/</c> — pdfium reaches a developer's machine and a
    /// CI runner and stops there. Four test projects consume harness *source* through a linked
    /// <c>&lt;Compile&gt;</c>, which puts no package in the referrer's graph and no project in this
    /// closure.</para>
    /// <para>DEP008 covers the policy list from the lock files now that the chain resolves. What it
    /// cannot see is <c>IsPackable</c>: a packable project added to <c>projects</c> would satisfy
    /// the gate and turn the whole duty table live in silence. That is the gap this row is for.</para>
    /// <para>The UNION of the two closures is walked, not the rasteriser's alone. Since RE-1099 the
    /// reader's is a subset, so the union is the rasteriser's — but the duty argument is owed by
    /// every project that resolves any package in either scope, and a future private reference
    /// somewhere else would make the reader's closure hold a directory the rasteriser's does not.
    /// Taking the union costs one line and means this row cannot go partly blind.</para>
    /// </remarks>
    [Fact]
    public void Nothing_in_the_pdfium_graph_packs_and_nothing_in_it_is_an_engine_project()
    {
        string root = RepoRoot();
        var packable = new List<string>();
        var inSrc = new List<string>();
        HashSet<string> closure = ResolutionClosure("PDFtoImage");
        closure.UnionWith(ResolutionClosure(Reader));

        foreach (string directory in closure)
        {
            string file = Path.Combine(
                root,
                directory.Replace('/', Path.DirectorySeparatorChar),
                Path.GetFileName(directory) + ".csproj");

            Assert.True(File.Exists(file), $"{directory} has no csproj named after it: {file}");

            // The repo default in Directory.Build.props is IsPackable=false, but every project in
            // this closure states it for itself — so the value is read rather than inferred, and an
            // <IsPackable>true</IsPackable> here reddens whether the default moves or not.
            string[] declared =
            [
                .. XDocument
                    .Load(file)
                    .Descendants()
                    .Where(static element => string.Equals(
                        element.Name.LocalName,
                        "IsPackable",
                        StringComparison.Ordinal))
                    .Select(static element => element.Value.Trim()),
            ];

            if (declared.Length != 1 || !string.Equals(declared[0], "false", StringComparison.OrdinalIgnoreCase))
            {
                packable.Add($"{directory} declares IsPackable {(declared.Length == 0 ? "nowhere" : string.Join("/", declared))}");
            }

            if (directory.StartsWith("src/", StringComparison.Ordinal))
            {
                inSrc.Add(directory);
            }
        }

        Assert.True(
            packable.Count == 0,
            "every project in the pdfium chain's graph must state IsPackable=false: a packable one "
            + "puts a pdfium native inside a shipped artefact, which turns every attribution duty "
            + "in ADR-012's per-component table into a bill the packages do not discharge "
            + $"({string.Join(", ", packable.Order(StringComparer.Ordinal))}).");

        Assert.True(
            inSrc.Count == 0,
            "these engine projects are in the pdfium chain's graph, so a Rendlio.Sheets consumer "
            + "would resolve pdfium: the one engine edge in the closure is the harness referencing "
            + "src/Rendlio.Ooxml, which points the other way and cannot carry a package "
            + $"({string.Join(", ", inSrc.Order(StringComparer.Ordinal))}).");
    }

    /// <summary>
    /// The projects one package resolves in: every project that names it in a
    /// <c>PackageReference</c>, plus — for each such project whose reference is not
    /// <c>PrivateAssets="all"</c> — every project that reaches it through <c>ProjectReference</c>
    /// edges, transitively.
    /// </summary>
    /// <param name="id">The package id, exactly as a <c>PackageReference</c> spells it.</param>
    /// <returns>Repo-relative project directories, unordered.</returns>
    /// <remarks>
    /// <para>Computed from the project files rather than from the lock files, so it is the same
    /// walk whether or not a restore has run, and so a referrer added in the same change as its
    /// policy row is still measured. Edges are read out of every <c>csproj</c>, <c>props</c> and
    /// <c>targets</c> in the tree — a <c>ProjectReference</c> in an imported file is an edge
    /// too.</para>
    /// <para><b>Why the roots are the declaring projects rather than one named project.</b> Until
    /// RE-1099 this walk was rooted at <see cref="Pipeline"/>, which was sound while every package
    /// in scope entered the tree there. <c>PrivateAssets="all"</c> ended that: a private reference
    /// resolves in its own project and in none of its referrers, so two packages declared side by
    /// side in one csproj now have different closures. Reading the roots — and the privacy — off
    /// the same csproj files the build reads is what keeps this a measurement of the tree instead
    /// of a second copy of the policy.</para>
    /// <para>A package that no project declares has no root and would come back empty, which
    /// <see cref="ResolutionClosure"/> refuses rather than reporting: the five ids that arrive
    /// under <c>PDFtoImage</c> are measured against <em>its</em> closure, deliberately.</para>
    /// </remarks>
    private static HashSet<string> ResolutionClosure(string id)
    {
        Dictionary<string, List<string>> referrersOf = ReferrersOf();
        var graph = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        int declarations = 0;

        foreach ((string directory, bool flows) in Declarations(id))
        {
            declarations++;
            graph.Add(directory);

            if (flows)
            {
                pending.Push(directory);
            }
        }

        Assert.True(
            declarations > 0,
            $"no project in the tree names '{id}' in a PackageReference, so its resolution closure "
            + "is empty and every assertion over it would be vacuous. A package that only ever "
            + "arrives transitively has to be measured against the closure of the package that "
            + "brings it in.");

        while (pending.Count > 0)
        {
            string directory = pending.Pop();
            if (!referrersOf.TryGetValue(directory, out List<string>? referrers))
            {
                continue;
            }

            foreach (string referrer in referrers)
            {
                if (graph.Add(referrer))
                {
                    pending.Push(referrer);
                }
            }
        }

        return graph;
    }

    /// <summary>
    /// Every project that declares <paramref name="id"/>, and whether that declaration flows the
    /// package on to the project's own referrers.
    /// </summary>
    /// <param name="id">The package id.</param>
    /// <returns>The declaring directory and its asset flow, one row per declaration.</returns>
    /// <remarks>
    /// <c>PrivateAssets="all"</c> is read in both spellings MSBuild accepts — the attribute and the
    /// child element — because a reference written the other way would otherwise read as flowing
    /// and quietly widen the closure this measures.
    /// </remarks>
    private static IEnumerable<(string Directory, bool Flows)> Declarations(string id)
    {
        string root = RepoRoot();

        foreach (string file in ProjectFiles())
        {
            foreach (XElement reference in XDocument
                .Load(Path.Combine(root, file))
                .Descendants()
                .Where(static element => string.Equals(
                    element.Name.LocalName,
                    "PackageReference",
                    StringComparison.Ordinal))
                .Where(element => string.Equals(
                    element.Attribute("Include")?.Value,
                    id,
                    StringComparison.Ordinal)))
            {
                string private_ = reference.Attribute("PrivateAssets")?.Value
                    ?? reference
                        .Elements()
                        .FirstOrDefault(static element => string.Equals(
                            element.Name.LocalName,
                            "PrivateAssets",
                            StringComparison.Ordinal))
                        ?.Value
                    ?? string.Empty;

                yield return (DirectoryOf(file), !string.Equals(private_.Trim(), "all", StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    /// <summary>Every project directory, mapped to the directories that <c>ProjectReference</c> it.</summary>
    /// <returns>The reverse edge map.</returns>
    private static Dictionary<string, List<string>> ReferrersOf()
    {
        string root = RepoRoot();
        var referrersOf = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        int projectFiles = 0;
        int references = 0;

        foreach (string file in ProjectFiles())
        {
            projectFiles++;

            // An imported .props/.targets contributes its edges to whichever project imports it,
            // which the walk cannot know — so its own directory is used, which can only ever make
            // the closure larger. A larger closure is a red test, never a silent widening.
            string owner = DirectoryOf(file);

            foreach (XElement reference in XDocument
                .Load(Path.Combine(root, file))
                .Descendants()
                .Where(static element => string.Equals(
                    element.Name.LocalName,
                    "ProjectReference",
                    StringComparison.Ordinal)))
            {
                references++;

                string include = (reference.Attribute("Include")?.Value ?? string.Empty)
                    .Replace('\\', '/');
                string target = Path
                    .GetRelativePath(root, Path.GetFullPath(Path.Combine(root, DirectoryOf(file), include)))
                    .Replace(Path.DirectorySeparatorChar, '/');

                if (!referrersOf.TryGetValue(DirectoryOf(target), out List<string>? list))
                {
                    referrersOf[DirectoryOf(target)] = list = [];
                }

                list.Add(owner);
            }
        }

        // A walk that finds nothing would make every assertion over its result vacuous.
        Assert.True(projectFiles > 20, $"the walk found only {projectFiles} project files under {root}");
        Assert.True(references > 0, "the walk found no ProjectReference at all, so it asserts nothing");

        return referrersOf;
    }

    /// <summary>The directory of a repo-relative, forward-slashed project file path.</summary>
    /// <param name="relative">The path.</param>
    /// <returns>
    /// Its directory, forward-slashed and without a trailing slash; <c>"."</c> for a file at the
    /// repo root, which <c>Directory.Build.props</c> and <c>Directory.Packages.props</c> are.
    /// </returns>
    private static string DirectoryOf(string relative) =>
        relative.LastIndexOf('/') is var slash && slash < 0 ? "." : relative[..slash];

    [Fact]
    public void FS_13_records_OPEN_1_as_resolved_by_the_ADR()
    {
        string open1 = Line(Fs13, "| OPEN-1 |");

        Assert.Contains("Resolved", open1, StringComparison.Ordinal);
        Assert.Contains(Adr, open1, StringComparison.Ordinal);

        // The scope is half the resolution: OPEN-1 was closed as "usable" BECAUSE the chain is
        // contained, so the row has to name the project the reference is in. Asserted on the
        // pipeline and not on `Harness`, which is a prefix of it and would pass on either wording.
        Assert.Contains(Pipeline, open1, StringComparison.Ordinal);

        // The register is not the only place that called the chain unaudited. §3 step 2 named
        // OPEN-1 in the normative sentence, and that is the copy whoever builds the diff pipeline
        // actually reads.
        Assert.Contains(Adr, Step2(), StringComparison.Ordinal);
        Assert.DoesNotContain("licence chain audit is OPEN-1", Read(Fs13), StringComparison.Ordinal);
    }

    /// <summary>FS-13 §3's rasterisation step — the normative sentence naming the renderer.</summary>
    /// <returns>The step's whole line.</returns>
    private static string Step2() => Line(Fs13, "2. **Rasterise both PDFs at 150 dpi.**");

    /// <summary>
    /// The single line of <paramref name="relative"/> starting with <paramref name="startsWith"/>.
    /// Asserting there is exactly one is what stops a renamed heading or a reflowed table row from
    /// turning an assertion about that line into an assertion about nothing.
    /// </summary>
    /// <param name="relative">Repo-relative path of the document.</param>
    /// <param name="startsWith">The line's opening text.</param>
    /// <returns>The matching line, without its line ending.</returns>
    private static string Line(string relative, string startsWith)
    {
        string[] matches =
        [
            .. Read(relative)
                .Split('\n')
                .Select(static line => line.TrimEnd('\r'))
                .Where(line => line.StartsWith(startsWith, StringComparison.Ordinal)),
        ];

        Assert.True(
            matches.Length == 1,
            $"{relative} has {matches.Length} lines starting '{startsWith}', so an assertion about "
            + "that line would measure the wrong text, or nothing at all.");

        return matches[0];
    }

    /// <summary>The version <c>Directory.Packages.props</c> pins for one package id.</summary>
    /// <param name="id">The package id, exactly as the pin spells it.</param>
    /// <returns>The pinned version.</returns>
    private static string PinnedVersion(string id)
    {
        string[] versions =
        [
            .. XDocument
                .Load(Path.Combine(RepoRoot(), Pins))
                .Descendants()
                .Where(static element => string.Equals(
                    element.Name.LocalName,
                    "PackageVersion",
                    StringComparison.Ordinal))
                .Where(element => string.Equals(
                    element.Attribute("Include")?.Value,
                    id,
                    StringComparison.Ordinal))
                .Select(static element => element.Attribute("Version")?.Value ?? string.Empty),
        ];

        Assert.True(versions.Length == 1, $"{Pins} pins '{id}' {versions.Length} times; expected exactly one.");
        Assert.NotEqual(string.Empty, versions[0]);

        return versions[0];
    }

    /// <summary>One <c>packages</c> entry of the policy file, detached from the parsed document.</summary>
    /// <param name="id">The package id the entry records.</param>
    /// <returns>The entry.</returns>
    private static JsonElement PolicyEntry(string id)
    {
        using var document = JsonDocument.Parse(Read(Policy));

        JsonElement[] matches =
        [
            .. document.RootElement
                .GetProperty("packages")
                .EnumerateArray()
                .Where(entry => string.Equals(
                    entry.GetProperty("id").GetString(),
                    id,
                    StringComparison.Ordinal))
                .Select(static entry => entry.Clone()),
        ];

        Assert.True(matches.Length == 1, $"{Policy} has {matches.Length} entries for '{id}'; expected exactly one.");

        return matches[0];
    }

    /// <summary>The FS-00 §5 licence attestation recorded for one package.</summary>
    /// <param name="id">The package id.</param>
    /// <returns>The entry's <c>evidence</c> text.</returns>
    private static string Evidence(string id) =>
        PolicyEntry(id).GetProperty("evidence").GetString() ?? string.Empty;

    /// <summary>
    /// The longest character-wise common prefix of <paramref name="values"/> — the family a
    /// <c>projects</c> list forms, which is what a record naming a scope has to be naming.
    /// </summary>
    /// <param name="values">A policy row's project directories; must not be empty.</param>
    /// <returns>The prefix, which for a single directory is that directory.</returns>
    private static string CommonPrefix(string[] values)
    {
        string prefix = values[0];

        foreach (string value in values)
        {
            int shared = 0;

            while (shared < prefix.Length && shared < value.Length && prefix[shared] == value[shared])
            {
                shared++;
            }

            prefix = prefix[..shared];
        }

        return prefix;
    }

    /// <summary>The project directories a <c>projects-only</c> entry admits its package into.</summary>
    /// <param name="entry">A policy <c>packages</c> entry.</param>
    /// <returns>The declared project directories.</returns>
    private static string[] Projects(JsonElement entry) =>
    [
        .. entry
            .GetProperty("projects")
            .EnumerateArray()
            .Select(static project => project.GetString() ?? string.Empty),
    ];

    /// <summary>Repo-relative paths of every project file a <c>ProjectReference</c> can live in.</summary>
    /// <returns>The paths, with forward slashes.</returns>
    private static IEnumerable<string> ProjectFiles()
    {
        string root = RepoRoot();
        string[] pruned = ["bin", "obj", ".git", ".vs", "artifacts", "corpus", "TestResults", "node_modules"];
        string[] extensions = [".csproj", ".props", ".targets"];
        var pending = new Stack<string>([root]);

        while (pending.Count > 0)
        {
            string directory = pending.Pop();

            foreach (string child in Directory.EnumerateDirectories(directory))
            {
                if (!pruned.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
                {
                    pending.Push(child);
                }
            }

            foreach (string file in Directory.EnumerateFiles(directory))
            {
                if (extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                {
                    yield return Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
                }
            }
        }
    }

    /// <summary>Reads a repo-relative text file whole.</summary>
    /// <param name="relative">Repo-relative path, with forward slashes.</param>
    /// <returns>The file's text.</returns>
    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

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
