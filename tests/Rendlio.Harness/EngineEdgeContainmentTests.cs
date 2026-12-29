using System.Xml.Linq;

namespace Rendlio.Harness;

/// <summary>
/// This assembly reaches no engine project — a claim about two project files since RE-1047, and
/// about one before it.
/// </summary>
/// <remarks>
/// <para><strong>The rule.</strong> §2 of this project's README states what the byte factories
/// exist for: a fixture may not follow the code under test, so <c>HostileFileFactory</c>,
/// <c>ZipBuilder</c>, <c>NumFixtures</c> and <c>MinimalPdf</c> write their own bytes, and this
/// assembly references no engine project. A fixture built from the value the code under test
/// computes cannot falsify it.</para>
/// <para><strong>Why it needs asserting now.</strong> Until the FS-13 §3 pipeline was lifted into
/// <c>tests/Rendlio.Harness.Pipeline</c>, the rule was self-evident from one file: this csproj
/// declared no <c>ProjectReference</c> at all, so there was no graph to audit. It declares one now,
/// and §1's table says in those words that the rule is "held one hop further out: the pipeline
/// library takes no <c>ProjectReference</c> either". That sentence was the whole enforcement.</para>
/// <para><strong>Nothing else in the tree can see it.</strong>
/// <c>tests/Rendlio.Cli.Tests/Adr012RasteriserPinTests</c> walks the pipeline's <em>referrers</em>,
/// because that is the direction pdfium travels; an edge pointing the other way — out of the
/// pipeline into <c>src/</c> — puts no package in an engine project's graph, so it is invisible to
/// that walk and to <c>tools/licence-gate</c>'s DEP008 alike, and RENDLIO001-005 never see a project
/// outside <c>src/</c>. The failure this catches is a build-order <c>ProjectReference</c> to
/// <c>src/Rendlio.Cli</c> added next door for convenience — the one thing
/// <c>RendlioSheetsCli.Binary()</c>'s output-path walk exists to avoid — after which the factories
/// would reference the engine transitively and no gate would say so.</para>
/// <para>Asserted structurally, the way <see cref="FakeTimeProviderSitingTests"/> pins where the
/// clock lives: the property is a property of the project files, so the project files are what gets
/// read.</para>
/// </remarks>
public sealed class EngineEdgeContainmentTests
{
    /// <summary>This project — the one whose byte factories the rule is about.</summary>
    private const string Harness = "tests/Rendlio.Harness";

    /// <summary>The lifted FS-13 §3 pipeline, and the one edge this project declares.</summary>
    private const string Pipeline = "tests/Rendlio.Harness.Pipeline";

    private const string RealWorkbooks = "tests/Rendlio.Harness.RealWorkbooks";

    [Fact]
    public void No_reference_edge_out_of_this_assembly_reaches_an_engine_project()
    {
        string[] reached = [.. Closure(Harness).Order(StringComparer.Ordinal)];

        // A walk that found no edge at all would satisfy the assertion below by having read
        // nothing. This project declares exactly one edge, so finding it is the control.
        reached.ShouldContain(
            Pipeline,
            $"the outgoing walk did not find {Harness}'s ProjectReference to {Pipeline}, so what it "
                + $"reports about src/ is a statement about an empty set. Found: {string.Join(", ", reached)}");

        string[] engine =
        [
            .. reached.Where(static directory => directory.StartsWith("src/", StringComparison.Ordinal)),
        ];

        engine.ShouldBeEmpty(
            $"{Harness} reaches these engine projects through ProjectReference edges: "
                + $"{string.Join(", ", engine)}. Its byte factories write their own bytes precisely "
                + "so a fixture cannot follow the code under test (README §2), and this assembly is "
                + $"where the fixtures the FS-13 §3 pipeline runs on come from. An engine edge in "
                + $"{Pipeline} is an engine edge here, one hop out — which is why "
                + "RendlioSheetsCli.Binary() locates the built CLI by walking its own output path "
                + "instead of taking a build-order reference to src/Rendlio.Cli.");
    }

    [Fact]
    public void The_lifted_pipeline_declares_no_project_reference_of_its_own()
    {
        // The reader is shown to see an edge where there is one before it is believed about a
        // project where there is none.
        ReferencesOut(Harness).ShouldBe([Pipeline, RealWorkbooks]);
        ReferencesOut(RealWorkbooks).ShouldBe([Pipeline], "it starts the built program and references no engine project");

        IReadOnlyList<string> outgoing = ReferencesOut(Pipeline);

        outgoing.ShouldBeEmpty(
            $"{Pipeline} declares a ProjectReference to {string.Join(", ", outgoing)}. Its csproj "
                + "and this project's README §1 both state that it takes none, and that is what "
                + "keeps the rule above cheap to hold: with no outgoing edge there is no graph to "
                + "audit. A reference a later FS-13 §3 step genuinely needs is a decision to record "
                + "in both those files and here — not an edge to add quietly.");
    }

    /// <summary>
    /// Every project directory reachable from one project through outgoing
    /// <c>ProjectReference</c> edges, transitively.
    /// </summary>
    /// <param name="startDirectory">Repo-relative, forward-slashed project directory.</param>
    /// <returns>The directories reached; the start itself is not one of them.</returns>
    private static HashSet<string> Closure(string startDirectory)
    {
        var reached = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>([startDirectory]);

        while (pending.Count > 0)
        {
            foreach (string target in ReferencesOut(pending.Pop()))
            {
                if (reached.Add(target))
                {
                    pending.Push(target);
                }
            }
        }

        return reached;
    }

    /// <summary>The project directories one project declares a <c>ProjectReference</c> to.</summary>
    /// <param name="directory">Repo-relative, forward-slashed project directory.</param>
    /// <returns>The targets' directories, ordinal-sorted and deduplicated.</returns>
    /// <remarks>
    /// Read from the project's own file and from every <c>Directory.Build.props</c> or
    /// <c>.targets</c> above it, because an edge declared in an imported file is an edge too —
    /// <c>src/Directory.Build.props</c> gives every engine project one. MSBuild imports only the
    /// nearest of those; taking all of them can only make the result larger, and larger is a red
    /// test rather than a missed edge.
    /// </remarks>
    private static IReadOnlyList<string> ReferencesOut(string directory)
    {
        var targets = new SortedSet<string>(StringComparer.Ordinal);

        foreach (string file in EdgeFiles(directory))
        {
            foreach (XElement reference in XDocument
                .Load(file)
                .Descendants()
                .Where(static element => string.Equals(
                    element.Name.LocalName,
                    "ProjectReference",
                    StringComparison.Ordinal)))
            {
                targets.Add(Target(file, reference.Attribute("Include")?.Value ?? string.Empty));
            }
        }

        return [.. targets];
    }

    /// <summary>The files one project's <c>ProjectReference</c> edges can be declared in.</summary>
    /// <param name="directory">Repo-relative, forward-slashed project directory.</param>
    /// <returns>Absolute paths of its project file(s) and of every ancestor MSBuild import.</returns>
    private static IEnumerable<string> EdgeFiles(string directory)
    {
        string root = Root();
        string absolute = Path.Combine(root, directory.Replace('/', Path.DirectorySeparatorChar));

        string[] projects = [.. Directory.EnumerateFiles(absolute, "*.csproj").Order(StringComparer.Ordinal)];

        projects.ShouldNotBeEmpty(
            $"{directory} holds no csproj, so the walk would report it as declaring no edge for the "
                + "wrong reason.");

        foreach (string project in projects)
        {
            yield return project;
        }

        for (DirectoryInfo? walk = new(absolute); walk is not null; walk = walk.Parent)
        {
            foreach (string name in Imports)
            {
                string import = Path.Combine(walk.FullName, name);
                if (File.Exists(import))
                {
                    yield return import;
                }
            }

            if (string.Equals(walk.FullName, root, StringComparison.Ordinal))
            {
                break;
            }
        }
    }

    /// <summary>The implicit MSBuild imports that can carry an edge into a project.</summary>
    private static string[] Imports => ["Directory.Build.props", "Directory.Build.targets"];

    /// <summary>The directory a <c>ProjectReference</c>'s <c>Include</c> points at.</summary>
    /// <param name="declaringFile">Absolute path of the file the edge is declared in.</param>
    /// <param name="include">The <c>Include</c> attribute, as written.</param>
    /// <returns>The target's repo-relative, forward-slashed directory.</returns>
    /// <remarks>
    /// <c>$(MSBuildThisFileDirectory)</c> resolves against the declaring file, which is how
    /// <c>src/Directory.Build.props</c> writes the analyzer edge. Any other MSBuild property is
    /// refused rather than guessed at: a path this method could not resolve would be an edge the
    /// walk silently did not follow, which is the one way it could report containment it had not
    /// measured. Separators are normalised both ways round — a csproj writes them with backslashes
    /// and the Linux leg of the platform-sensitivity gate runs this same walk.
    /// </remarks>
    private static string Target(string declaringFile, string include)
    {
        string declaringDirectory = Path.GetDirectoryName(declaringFile)!;
        string path = include
            .Replace(
                "$(MSBuildThisFileDirectory)",
                declaringDirectory + Path.DirectorySeparatorChar,
                StringComparison.Ordinal)
            .Replace('\\', Path.DirectorySeparatorChar);

        path.Contains("$(", StringComparison.Ordinal).ShouldBeFalse(
            $"a ProjectReference in {declaringFile} points at '{include}', whose MSBuild property "
                + "this walk cannot resolve — so the edge would not be followed and the containment "
                + "asserted above would describe a smaller graph than the build's.");

        string target = Path.GetFullPath(Path.Combine(declaringDirectory, path));

        return Path
            .GetRelativePath(Root(), Path.GetDirectoryName(target)!)
            .Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walked up from the test assembly rather
    /// than taken from a compile-time source path, which CI's deterministic-path rewriting erases.
    /// </summary>
    /// <returns>The absolute repo root.</returns>
    /// <exception cref="InvalidOperationException">No <c>rendlio.sln</c> above the test assembly.</exception>
    private static string Root()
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
