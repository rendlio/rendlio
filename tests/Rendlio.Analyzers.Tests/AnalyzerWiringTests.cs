using System.Collections.Immutable;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rendlio.Analyzers.Tests;

/// <summary>
/// Guards the half of FS-12 §13 that unit tests cannot reach: that the rules are actually attached
/// to the engine projects. An analyzer nobody references is a green build with nothing enforced, and
/// the failure mode is silent — so the wiring is pinned here the same way the build-platform pin is
/// pinned in <c>tests/Rendlio.Cli.Tests/RepoBuildConfigurationTests.cs</c>.
/// </summary>
public sealed class AnalyzerWiringTests
{
    private const string AnalyzerProject = "Rendlio.Analyzers";

    /// <summary>FS-00 §9's live rules. RENDLIO002/003 are separate work items; RENDLIO004 is M4.</summary>
    private static readonly string[] LiveRules = ["RENDLIO001", "RENDLIO005"];

    [Fact]
    public void The_analyzer_is_attached_to_every_project_under_src()
    {
        XElement reference = AnalyzerProjectReference();

        // OutputItemType="Analyzer" is what makes the compiler load it as a rule set rather than
        // link it; ReferenceOutputAssembly="false" keeps Rendlio.Analyzers.dll out of the engine
        // assemblies' reference sets, because it is a build-time extension and not a dependency.
        reference.Attribute("OutputItemType")?.Value.ShouldBe("Analyzer");
        reference.Attribute("ReferenceOutputAssembly")?.Value.ShouldBe("false");

        File.Exists(ResolvedIncludePath(reference)).ShouldBeTrue(
            "The analyzer ProjectReference in src/Directory.Build.props does not resolve to a file.");
    }

    [Fact]
    public void Only_the_analyzer_project_itself_is_excluded()
    {
        // An allowlist here would silently omit the next engine project someone adds, so the
        // condition has to be a single exclusion of the one project that cannot analyse itself.
        string condition = AnalyzerProjectReference().Parent?.Attribute("Condition")?.Value
            ?? throw new InvalidOperationException("The analyzer ItemGroup carries no Condition.");

        condition.ShouldBe($"'$(MSBuildProjectName)' != '{AnalyzerProject}'");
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
                    .Any(element => (element.Attribute("Include")?.Value ?? string.Empty)
                        .EndsWith($"{AnalyzerProject}.csproj", StringComparison.Ordinal)))
                .Select(project => Path.GetRelativePath(RepoRoot(), project)),
        ];

        offenders.ShouldBeEmpty();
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
        // when it started firing.
        string unshipped = File.ReadAllText(
            Path.Combine(SourceRoot(), AnalyzerProject, "AnalyzerReleases.Unshipped.md"));

        foreach (DiagnosticDescriptor descriptor in Descriptors())
        {
            unshipped.ShouldContain(descriptor.Id);
        }
    }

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
                .Where(element => (element.Attribute("Include")?.Value ?? string.Empty)
                    .EndsWith($"{AnalyzerProject}.csproj", StringComparison.Ordinal)),
        ];

        return references.ShouldHaveSingleItem();
    }

    /// <summary>The <c>Include</c> path, resolved the way MSBuild resolves it.</summary>
    private static string ResolvedIncludePath(XElement reference)
    {
        string include = (reference.Attribute("Include")?.Value ?? string.Empty)
            .Replace("$(MSBuildThisFileDirectory)", SourceRoot() + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            .Replace('\\', Path.DirectorySeparatorChar);

        return Path.GetFullPath(include);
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
