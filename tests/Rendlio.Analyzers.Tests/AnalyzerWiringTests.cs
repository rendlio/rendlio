using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// Guards the half of FS-12 §13 that unit tests cannot reach: that the rules are actually attached
/// to the engine projects, and that nothing downgrades them once they are. An analyzer nobody
/// references — or one every project suppresses — is a green build with nothing enforced, and the
/// failure mode is silent.
/// </summary>
/// <remarks>
/// <para>What these tests pin is the <em>declaration</em>: the item in
/// <c>src/Directory.Build.props</c>, and the absence of anything that turns the rules off. They do
/// not run a compiler, so they cannot prove the diagnostics reach a real build — that is the
/// `Build (warnings are errors)` step in <c>.github/workflows/build.yml</c>, and the probe ritual
/// (drop a violation into an engine project, build, delete it) that every round on this rule has
/// run by hand.</para>
/// <para><strong>Never write <c>element.Attribute(name)?.Value.ShouldBe(…)</c> here.</strong> The
/// null-conditional short-circuits the whole member chain including the <c>ShouldBe</c> call, so a
/// missing attribute asserts precisely nothing — it reads like a check and is not one. That mistake
/// shipped in round 1 of this work item: deleting <c>OutputItemType="Analyzer"</c> from the props
/// file left all six tests here green while an engine project with <c>Process.Start</c> in it built
/// clean. Use <see cref="AttributeOrNull"/>, which yields null and lets the assertion fail.</para>
/// </remarks>
public sealed class AnalyzerWiringTests
{
    private const string AnalyzerProject = "Rendlio.Analyzers";

    /// <summary>FS-00 §9's live rules. RENDLIO002/003 are separate work items; RENDLIO004 is M4.</summary>
    private static readonly string[] LiveRules = ["RENDLIO001", "RENDLIO005"];

    /// <summary>MSBuild properties that can suppress a diagnostic id the analyzer reports.</summary>
    private static readonly string[] SuppressingProperties = ["NoWarn", "WarningsNotAsErrors"];

    [Fact]
    public void Src_Directory_Build_props_loads_the_analyzer_as_an_analyzer()
    {
        XElement reference = AnalyzerProjectReference();

        // OutputItemType="Analyzer" is what makes the compiler load it as a rule set rather than
        // link it; ReferenceOutputAssembly="false" keeps Rendlio.Analyzers.dll out of the engine
        // assemblies' reference sets, because it is a build-time extension and not a dependency.
        // Both must be asserted as present — losing OutputItemType is the silent repo-wide
        // disabling of RENDLIO001 and RENDLIO005 that this file exists to catch.
        AttributeOrNull(reference, "OutputItemType").ShouldBe("Analyzer");
        AttributeOrNull(reference, "ReferenceOutputAssembly").ShouldBe("false");

        File.Exists(ResolvedIncludePath(reference)).ShouldBeTrue(
            "The analyzer ProjectReference in src/Directory.Build.props does not resolve to a file.");
    }

    [Fact]
    public void Only_the_analyzer_project_itself_is_excluded()
    {
        // An allowlist here would silently omit the next engine project someone adds, so the
        // condition has to be a single exclusion of the one project that cannot analyse itself.
        XElement itemGroup = AnalyzerProjectReference().Parent
            ?? throw new InvalidOperationException("The analyzer ProjectReference has no parent ItemGroup.");

        AttributeOrNull(itemGroup, "Condition").ShouldBe($"'$(MSBuildProjectName)' != '{AnalyzerProject}'");

        // A condition on the item itself would narrow the scope past the ItemGroup's, and the
        // assertion above would not see it.
        AttributeOrNull(AnalyzerProjectReference(), "Condition").ShouldBeNull();
    }

    [Fact]
    public void No_engine_project_carries_its_own_copy_of_the_reference()
    {
        // src/Directory.Build.props is the single source of truth. A per-project reference would
        // duplicate the analyzer and let one project drift out of scope unnoticed.
        string[] offenders =
        [
            .. EngineProjects()
                .Where(project => XDocument.Load(project)
                    .Descendants()
                    .Where(element => string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal))
                    .Any(element => (AttributeOrNull(element, "Include") ?? string.Empty)
                        .EndsWith($"{AnalyzerProject}.csproj", StringComparison.Ordinal)))
                .Select(project => Path.GetRelativePath(RepoRoot(), project)),
        ];

        offenders.ShouldBeEmpty();
    }

    [Fact]
    public void Nothing_in_the_repo_downgrades_the_live_rules()
    {
        // The second silent-disable route, and the cheaper one to take by accident: the wiring can
        // be perfect while a `dotnet_diagnostic.RENDLIO001.severity = none` line or a NoWarn entry
        // turns the rule off everywhere. Both descriptors default to Error, so TreatWarningsAsErrors
        // is irrelevant to them — these two are the vectors that are not.
        string[] downgrades = [.. EditorConfigDowngrades().Concat(ProjectFileSuppressions())];

        downgrades.ShouldBeEmpty();
    }

    [Fact]
    public void The_analyzer_targets_netstandard20_as_roslyn_requires()
    {
        var project = XDocument.Load(Path.Combine(SourceRoot(), AnalyzerProject, $"{AnalyzerProject}.csproj"));

        project.Descendants()
            .Where(element => string.Equals(element.Name.LocalName, "TargetFramework", StringComparison.Ordinal))
            .Select(element => element.Value)
            .ShouldBe(["netstandard2.0"]);
    }

    [Fact]
    public void The_assembly_reports_exactly_the_live_rules_at_error_severity()
    {
        ImmutableArray<DiagnosticDescriptor> descriptors = Descriptors();

        descriptors.Select(descriptor => descriptor.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ShouldBe(LiveRules);

        // FS-12 §13: "severity error". A warning would be an advisory, and the CI build step that
        // relies on these being build-breaking would pass with a violation in the tree.
        foreach (DiagnosticDescriptor descriptor in descriptors)
        {
            descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Error, descriptor.Id);
            descriptor.IsEnabledByDefault.ShouldBeTrue(descriptor.Id);
        }
    }

    [Fact]
    public void Every_reported_rule_is_declared_in_the_release_tracking_file()
    {
        // RS2008's ledger. Without it a rule id can appear in a consumer's build with no record of
        // when it started firing. Reads Unshipped only, which is where both live rules are today;
        // this needs Shipped too once a rule graduates.
        string unshipped = File.ReadAllText(
            Path.Combine(SourceRoot(), AnalyzerProject, "AnalyzerReleases.Unshipped.md"));

        foreach (DiagnosticDescriptor descriptor in Descriptors())
        {
            unshipped.ShouldContain(descriptor.Id);
        }
    }

    /// <summary>
    /// The attribute's value, or null when the attribute is absent — so a missing attribute fails
    /// the assertion instead of skipping it. See this class's remarks for why
    /// <c>Attribute(name)?.Value.ShouldBe(…)</c> must never be used in its place.
    /// </summary>
    private static string? AttributeOrNull(XElement element, string name) => element.Attribute(name)?.Value;

    /// <summary>Every <c>.editorconfig</c> line that sets a RENDLIO rule to anything but error.</summary>
    private static IEnumerable<string> EditorConfigDowngrades()
    {
        foreach (string file in RepoFiles(".editorconfig"))
        {
            string[] lines = File.ReadAllLines(file);
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index].Trim();
                if (!line.StartsWith("dotnet_diagnostic.RENDLIO", StringComparison.Ordinal)
                    || line.EndsWith("= error", StringComparison.Ordinal))
                {
                    continue;
                }

                yield return $"{Path.GetRelativePath(RepoRoot(), file)}:{index + 1}: {line}";
            }
        }
    }

    /// <summary>Every MSBuild property that suppresses a RENDLIO diagnostic id.</summary>
    private static IEnumerable<string> ProjectFileSuppressions()
    {
        IEnumerable<string> files = RepoFiles("*.csproj")
            .Concat(RepoFiles("Directory.Build.props"))
            .Concat(RepoFiles("Directory.Build.targets"));

        foreach (string file in files)
        {
            IEnumerable<XElement> suppressions = XDocument.Load(file)
                .Descendants()
                .Where(element => SuppressingProperties.Contains(element.Name.LocalName, StringComparer.Ordinal))
                .Where(element => element.Value.Contains("RENDLIO", StringComparison.Ordinal));

            foreach (XElement suppression in suppressions)
            {
                yield return $"{Path.GetRelativePath(RepoRoot(), file)}: <{suppression.Name.LocalName}>{suppression.Value}</>";
            }
        }
    }

    /// <summary>Tracked files matching <paramref name="pattern"/>; build output is not tracked.</summary>
    private static string[] RepoFiles(string pattern) =>
        [
            .. Directory.GetFiles(RepoRoot(), pattern, SearchOption.AllDirectories)
                .Where(path => !IsBuildOutput(Path.GetRelativePath(RepoRoot(), path))),
        ];

    private static bool IsBuildOutput(string relativePath) =>
        relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar])
            .Any(segment => string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase));

    /// <summary>Every <c>DiagnosticDescriptor</c> the analyzer assembly can report.</summary>
    private static ImmutableArray<DiagnosticDescriptor> Descriptors()
    {
        Type[] analyzers =
        [
            .. typeof(BannedApiAnalyzer).Assembly
                .GetTypes()
                .Where(type => !type.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(type)),
        ];

        // Self-check: reflection finding nothing would make every assertion above vacuous.
        analyzers.ShouldNotBeEmpty();

        return
        [
            .. analyzers.SelectMany(type =>
            {
                // Roslyn only loads a type the attribute marks, so an analyzer without it is
                // dead code that still looks wired.
                type.GetCustomAttributes(typeof(DiagnosticAnalyzerAttribute), inherit: false)
                    .ShouldNotBeEmpty(type.Name);

                object instance = Activator.CreateInstance(type)
                    ?? throw new InvalidOperationException($"{type.Name} has no parameterless constructor.");

                return ((DiagnosticAnalyzer)instance).SupportedDiagnostics;
            }),
        ];
    }

    private static XElement AnalyzerProjectReference()
    {
        XElement[] references =
        [
            .. XDocument.Load(Path.Combine(SourceRoot(), "Directory.Build.props"))
                .Descendants()
                .Where(element => string.Equals(element.Name.LocalName, "ProjectReference", StringComparison.Ordinal))
                .Where(element => (AttributeOrNull(element, "Include") ?? string.Empty)
                    .EndsWith($"{AnalyzerProject}.csproj", StringComparison.Ordinal)),
        ];

        return references.ShouldHaveSingleItem();
    }

    /// <summary>The <c>Include</c> path, resolved the way MSBuild resolves it.</summary>
    private static string ResolvedIncludePath(XElement reference)
    {
        string include = AttributeOrNull(reference, "Include")
            ?? throw new InvalidOperationException("The analyzer ProjectReference has no Include attribute.");

        return Path.GetFullPath(include
            .Replace("$(MSBuildThisFileDirectory)", SourceRoot() + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            .Replace('\\', Path.DirectorySeparatorChar));
    }

    /// <summary>Every engine project file — the set <c>src/Directory.Build.props</c> governs.</summary>
    private static string[] EngineProjects()
    {
        string[] projects = Directory.GetFiles(SourceRoot(), "*.csproj", SearchOption.AllDirectories);

        // Self-check: an empty src/ tree would make No_engine_project_carries_its_own_copy pass for
        // the wrong reason.
        projects.Length.ShouldBeGreaterThan(1);

        return projects;
    }

    private static string SourceRoot() => Path.Combine(RepoRoot(), "src");

    /// <summary>
    /// The repo root, identified by <c>rendlio.sln</c>. Walks up from the test assembly rather than
    /// using a compile-time source path, which CI's deterministic-path rewriting breaks.
    /// </summary>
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
